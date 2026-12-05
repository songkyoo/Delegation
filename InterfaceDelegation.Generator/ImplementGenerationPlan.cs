using Macaron.Delegation;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

using static Macaron.Delegation.DelegationPropertyAccessors;

namespace Macaron.InterfaceDelegation;

internal sealed record ImplementGenerationPlan(
    ILookup<AttributeData, ImplementMemberPlan> Members,
    ILookup<AttributeData, Diagnostic> Diagnostics
)
{
    public static ImplementGenerationPlan Create(
        INamedTypeSymbol typeSymbol,
        ImmutableArray<ImplementGenerationContext> contexts,
        CancellationToken cancellationToken
    )
    {
        var implementationIndex = MemberComparisonHelper.CreateImplementationIndex(typeSymbol);
        var candidates = contexts
            .SelectMany(context => ImplementGenerationPolicy.PlanMembers(context, implementationIndex))
            .ToImmutableArray();
        var selections = new Dictionary<ImplementMemberPlan, ImplementMemberPlan>();
        var diagnostics = new List<(AttributeData Attribute, Diagnostic Diagnostic)>();

        foreach (var group in GetDeclarationGroups(candidates))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (SelectMember(group) is { } selection)
            {
                selections.Add(selection.Owner, selection.Member);

                continue;
            }

            var createDiagnostic = GetConflictDiagnosticFactory(group);
            var memberName = group[0].Member.SymbolName;
            var candidateDescriptions = string.Join(", ", group.Select(static candidate =>
            {
                return $"'{candidate.Member.Symbol.ToDisplayString()}' via '{candidate.Context.DeclaredSymbol.Name}'";
            }));

            foreach (var attribute in group.Select(static candidate => candidate.Context.Attribute).Distinct())
            {
                var location = attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();

                diagnostics.Add((attribute, createDiagnostic(location, memberName, candidateDescriptions)));
            }
        }

        var members = candidates
            .Where(selections.ContainsKey)
            .Select(candidate => selections[candidate])
            .ToLookup(static candidate => candidate.Context.Attribute);

        return new ImplementGenerationPlan(
            Members: members,
            Diagnostics: diagnostics.ToLookup(static item => item.Attribute, static item => item.Diagnostic)
        );
    }

    private static IEnumerable<ImplementMemberPlan[]> GetDeclarationGroups(
        ImmutableArray<ImplementMemberPlan> candidates
    )
    {
        var explicitGroups = candidates
            .Where(static candidate => candidate.Member.Declaration is ExplicitInterfaceDelegationMemberDeclaration)
            .GroupBy(static candidate => candidate.Member.Symbol, SymbolEqualityComparer.Default);

        foreach (var group in explicitGroups)
        {
            yield return [.. group];
        }

        var publicNames = candidates
            .Where(static candidate => candidate.Member.Declaration is not ExplicitInterfaceDelegationMemberDeclaration)
            .GroupBy(static candidate => candidate.Member.Symbol is IPropertySymbol { IsIndexer: true }
                ? "this[]"
                : candidate.Member.SymbolName
            );

        foreach (var name in publicNames)
        {
            if (name.Key != "this[]" && name.Any(static candidate => candidate.Member.Symbol is not IMethodSymbol))
            {
                yield return [.. name];

                continue;
            }

            var overloads = new List<List<ImplementMemberPlan>>();
            foreach (var candidate in name)
            {
                var group = overloads.Find(group => ImplementDeclarationSignature.OverloadsCollide(
                    group[0].Member.Symbol,
                    candidate.Member.Symbol
                ));

                if (group == null)
                {
                    overloads.Add([candidate]);
                }
                else
                {
                    group.Add(candidate);
                }
            }

            foreach (var group in overloads)
            {
                yield return group.ToArray();
            }
        }
    }

    private static (ImplementMemberPlan Owner, ImplementMemberPlan Member)? SelectMember(ImplementMemberPlan[] group)
    {
        var first = group[0];

        if (group.Length == 1)
        {
            return (first, first);
        }

        var comparer = SymbolEqualityComparer.Default;
        var requiredAccessors = first.Member.PropertyAccessors;

        foreach (var candidate in group.Skip(1))
        {
            if (!comparer.Equals(first.Context.DeclaredSymbol, candidate.Context.DeclaredSymbol)
                || !comparer.Equals(first.CallTarget, candidate.CallTarget)
                || !ImplementDeclarationSignature.CanShareImplementation(first.Member.Symbol, candidate.Member.Symbol)
            )
            {
                return null;
            }

            requiredAccessors |= candidate.Member.PropertyAccessors;
        }

        var owner = group.FirstOrDefault(static candidate =>
            candidate.Member.Declaration is OverrideDelegationMemberDeclaration
        ) ?? first;

        if (owner.Member.PropertyAccessors == requiredAccessors)
        {
            return (owner, owner);
        }

        // 두 계약이 같은 속성에 매핑되어도 각 인터페이스가 공개하는 접근자는 다를 수 있다.
        var getter = group.First(static candidate => candidate.Member.PropertyAccessors.HasFlag(Get));
        var setter = group.First(static candidate => candidate.Member.PropertyAccessors.HasFlag(Set));
        var member = owner.Member with { PropertyAccessors = requiredAccessors };

        return (owner, owner with
        {
            Member = member,
            Dispatch = getter.Dispatch,
            PropertySetterDispatch = setter.Dispatch,
        });
    }

    private static Func<Location?, string, string, Diagnostic> GetConflictDiagnosticFactory(ImplementMemberPlan[] group)
    {
        if (group[0].Member.Declaration is ExplicitInterfaceDelegationMemberDeclaration)
        {
            return ImplementDiagnostics.CreateConflictingExplicitDelegation;
        }

        return group.Any(static candidate => candidate.Member.Declaration is OverrideDelegationMemberDeclaration)
            ? ImplementDiagnostics.CreateConflictingOverride
            : ImplementDiagnostics.CreateConflictingImplicitDelegation;
    }
}
