using Macaron.Delegation;
using Microsoft.CodeAnalysis;

using static Macaron.Delegation.DelegationMemberGenerationDecision;
using static Macaron.InterfaceDelegation.ImplementationMode;
using static Macaron.Delegation.MethodReturnTypeComparison;
using static Microsoft.CodeAnalysis.Accessibility;

namespace Macaron.InterfaceDelegation;

internal static class ImplementGenerationPolicy
{
    public static IEnumerable<ImplementMemberPlan> PlanMembers(
        ImplementGenerationContext context,
        MemberImplementationIndex implementationIndex
    )
    {
        foreach (var symbol in DelegationMemberProvider.GetMembersIncludingBaseTypes(context.DelegationTypeSymbol))
        {
            if (!ImplementMemberRules.IsSupportedInterfaceMember(symbol)
                || symbol is IPropertySymbol { SetMethod.IsInitOnly: true }
            )
            {
                continue;
            }

            if (CreateMemberGenerationContext(context, symbol, implementationIndex) is { } member)
            {
                yield return CreateMemberPlan(context, member);
            }
        }
    }

    private static DelegationMemberGenerationContext? CreateMemberGenerationContext(
        ImplementGenerationContext context,
        ISymbol symbol,
        MemberImplementationIndex implementationIndex
    )
    {
        if (implementationIndex.HasExplicit(symbol))
        {
            return null;
        }

        var typeSymbol = context.DeclaredSymbol.ContainingType;
        var symbolName = symbol.Name;
        var implicitMember = implementationIndex.FindImplicit(symbol, symbolName, Match);
        var mode = symbolName == typeSymbol.Name ? Explicit : context.Mode;
        var canOverride = implicitMember is { IsAbstract: true }
            && !SymbolEqualityComparer.Default.Equals(implicitMember.ContainingType, typeSymbol);
        var decision = mode switch
        {
            Explicit => GenerateExplicitInterfaceImplementation,
            _ when canOverride => OverrideAbstractMember,
            Auto => GenerateExplicitInterfaceImplementation,
            _ => implicitMember == null ? Generate : Skip,
        };

        if (decision == Skip)
        {
            return null;
        }

        DelegationMemberDeclaration declaration = decision switch
        {
            Generate => new ImplicitDelegationMemberDeclaration(Accessibility: Public),
            GenerateExplicitInterfaceImplementation => new ExplicitInterfaceDelegationMemberDeclaration(
                symbol.ContainingType
            ),
            OverrideAbstractMember => new OverrideDelegationMemberDeclaration(Accessibility: Public),
            _ => throw new ArgumentOutOfRangeException(paramName: nameof(decision), actualValue: decision, message: null),
        };

        return new DelegationMemberGenerationContext(
            Symbol: symbol,
            SymbolName: symbolName,
            Declaration: declaration,
            PropertyAccessors: GetPropertyAccessors(symbol)
        );
    }

    private static ImplementMemberPlan CreateMemberPlan(
        ImplementGenerationContext context,
        DelegationMemberGenerationContext member
    )
    {
        var declaredSymbol = context.DeclaredSymbol;
        var targetType = DelegationTargetSymbol.GetDeclaredType(declaredSymbol);
        var interfaceType = member.Symbol.ContainingType;
        var isNominal = MemberComparisonHelper.ImplementsInterface(targetType, interfaceType);

        DelegationDispatch dispatch;

        if (!isNominal || SymbolEqualityComparer.Default.Equals(targetType, interfaceType))
        {
            dispatch = new DirectDelegationDispatch(declaredSymbol.Name);
        }
        else
        {
            dispatch = declaredSymbol is IFieldSymbol && targetType.TypeKind != TypeKind.Interface
                ? new ConstrainedFieldDelegationDispatch(declaredSymbol.Name, interfaceType)
                : new InterfaceCastDelegationDispatch(declaredSymbol.Name, interfaceType);
        }

        var callTarget = !isNominal
            ? context.StructuralImplementation?.FindImplicitImplementation(member.Symbol)
            : null;

        if (isNominal && targetType is INamedTypeSymbol { IsSealed: true } concreteType)
        {
            // 구체 타입이 고정되어 있으면 여러 인터페이스 선언이 같은 구체 멤버에 매핑되는지 확인할 수 있다.
            callTarget = concreteType.FindImplementationForInterfaceMember(member.Symbol);
        }

        return new ImplementMemberPlan(context, member, dispatch, callTarget ?? member.Symbol);
    }

    private static DelegationPropertyAccessors GetPropertyAccessors(ISymbol symbol)
    {
        var accessors = DelegationPropertyAccessors.None;

        if (symbol is IPropertySymbol property)
        {
            if (property.GetMethod != null)
            {
                accessors |= DelegationPropertyAccessors.Get;
            }

            if (property.SetMethod != null)
            {
                accessors |= DelegationPropertyAccessors.Set;
            }
        }

        return accessors;
    }
}
