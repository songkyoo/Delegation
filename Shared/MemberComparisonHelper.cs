using Microsoft.CodeAnalysis;

using static Microsoft.CodeAnalysis.Accessibility;
using static Microsoft.CodeAnalysis.SymbolDisplayFormat;
using static Microsoft.CodeAnalysis.TypeKind;

namespace Macaron.Delegation;

internal static class MemberComparisonHelper
{
    public static bool ImplementsInterface(ITypeSymbol typeSymbol, ITypeSymbol interfaceSymbol)
    {
        var comparer = SymbolEqualityComparer.Default;

        return
            comparer.Equals(typeSymbol, interfaceSymbol)
            || typeSymbol.AllInterfaces.Contains(interfaceSymbol, comparer);
    }

    internal static CompatibleImplementationChecker CreateCompatibleImplementationChecker(
        ITypeSymbol typeSymbol,
        Func<ISymbol, bool>? isAccessible = null
    )
    {
        var memberSymbols = GetComparableMembers(typeSymbol);

        if (isAccessible != null)
        {
            memberSymbols = memberSymbols.Where(isAccessible);
        }

        var implementationIndex = MemberImplementationIndex.Create(memberSymbols);

        return new CompatibleImplementationChecker(implementationIndex, isAccessible);
    }

    internal static MemberImplementationIndex CreateImplementationIndex(ITypeSymbol typeSymbol)
    {
        return MemberImplementationIndex.Create(GetImplementationCandidates(typeSymbol));
    }

    internal static bool MatchesMethodSignature(
        IMethodSymbol methodSymbol,
        string methodName,
        IMethodSymbol targetMethodSymbol,
        MethodReturnTypeComparison returnTypeComparison
    )
    {
        var comparer = SymbolEqualityComparer.Default;

        if (methodName != targetMethodSymbol.Name)
        {
            return false;
        }

        if (methodSymbol.Arity != targetMethodSymbol.Arity)
        {
            return false;
        }

        if (returnTypeComparison == MethodReturnTypeComparison.Match
            && !(methodSymbol.Arity == 0
                ? comparer.Equals(methodSymbol.ReturnType, targetMethodSymbol.ReturnType)
                : MatchSignatureTypes(methodSymbol.ReturnType, targetMethodSymbol.ReturnType)
            )
        )
        {
            return false;
        }

        if (methodSymbol.Parameters.Length != targetMethodSymbol.Parameters.Length)
        {
            return false;
        }

        for (var i = 0; i < methodSymbol.Parameters.Length; i++)
        {
            var parameterSymbol = methodSymbol.Parameters[i];
            var targetParameterSymbol = targetMethodSymbol.Parameters[i];

            var matchingType = methodSymbol.Arity == 0
                ? comparer.Equals(parameterSymbol.Type, targetParameterSymbol.Type)
                : MatchSignatureTypes(parameterSymbol.Type, targetParameterSymbol.Type);

            if (!matchingType)
            {
                return false;
            }

            if (parameterSymbol.RefKind != targetParameterSymbol.RefKind)
            {
                return false;
            }

            if (parameterSymbol.IsParams != targetParameterSymbol.IsParams)
            {
                return false;
            }
        }

        return true;
    }

    internal static bool MatchesPropertySignature(
        IPropertySymbol propertySymbol,
        string propertyName,
        IPropertySymbol targetPropertySymbol,
        DelegationPropertyAccessors propertyAccessors = DelegationPropertyAccessors.All
    )
    {
        var comparer = SymbolEqualityComparer.Default;

        if (!propertyName.Equals(targetPropertySymbol.Name)
            || !comparer.Equals(propertySymbol.Type, targetPropertySymbol.Type)
            || propertySymbol.Parameters.Length != targetPropertySymbol.Parameters.Length
        )
        {
            return false;
        }

        for (var i = 0; i < propertySymbol.Parameters.Length; i++)
        {
            var parameterSymbol = propertySymbol.Parameters[i];
            var targetParameterSymbol = targetPropertySymbol.Parameters[i];

            if (!comparer.Equals(parameterSymbol.Type, targetParameterSymbol.Type)
                || parameterSymbol.RefKind != targetParameterSymbol.RefKind
            )
            {
                return false;
            }
        }

        if (propertyAccessors.HasFlag(DelegationPropertyAccessors.Get)
            && propertySymbol.GetMethod != null
            && targetPropertySymbol.GetMethod == null
        )
        {
            return false;
        }

        return !propertyAccessors.HasFlag(DelegationPropertyAccessors.Set)
            || propertySymbol.SetMethod == null
            || targetPropertySymbol.SetMethod != null;
    }

    internal static bool MatchesEventSignature(
        IEventSymbol eventSymbol,
        string eventName,
        IEventSymbol targetEventSymbol
    )
    {
        var comparer = SymbolEqualityComparer.Default;

        return
            eventName.Equals(targetEventSymbol.Name)
            && comparer.Equals(eventSymbol.Type, targetEventSymbol.Type);
    }

    internal static bool MatchSignatureTypes(ITypeSymbol left, ITypeSymbol right)
    {
        if (SymbolEqualityComparer.Default.Equals(left, right))
        {
            return true;
        }

        return (left, right) switch
        {
            ({ TypeKind: Dynamic }, { SpecialType: SpecialType.System_Object }) =>
                true,

            ({ SpecialType: SpecialType.System_Object }, { TypeKind: Dynamic }) =>
                true,

            (
                ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } first,
                ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } second
            ) =>
                first.Ordinal == second.Ordinal,

            (IArrayTypeSymbol first, IArrayTypeSymbol second) =>
                first.Rank == second.Rank && MatchSignatureTypes(first.ElementType, second.ElementType),

            (IPointerTypeSymbol first, IPointerTypeSymbol second) =>
                MatchSignatureTypes(first.PointedAtType, second.PointedAtType),

            (INamedTypeSymbol first, INamedTypeSymbol second) =>
                SymbolEqualityComparer.Default.Equals(first.OriginalDefinition, second.OriginalDefinition)
                && (first.ContainingType == null || MatchSignatureTypes(first.ContainingType, second.ContainingType))
                && first.TypeArguments.Zip(second.TypeArguments, MatchSignatureTypes).All(static matches => matches),

            _ =>
                false,
        };
    }

    private static IEnumerable<ISymbol> GetImplementationCandidates(ITypeSymbol typeSymbol)
    {
        foreach (var memberSymbol in typeSymbol.GetMembers())
        {
            yield return memberSymbol;
        }

        var baseTypeSymbol = typeSymbol.BaseType;

        while (baseTypeSymbol != null && !IsSystemType(baseTypeSymbol))
        {
            foreach (var memberSymbol in baseTypeSymbol
                .GetMembers()
                .Where(symbol => symbol.DeclaredAccessibility != Private)
            )
            {
                yield return memberSymbol;
            }

            baseTypeSymbol = baseTypeSymbol.BaseType;
        }

        #region Local Functions
        static bool IsSystemType(ITypeSymbol symbol)
        {
            return symbol.ToDisplayString(FullyQualifiedFormat) is "object" or "global::System.ValueType";
        }
        #endregion
    }

    private static IEnumerable<ISymbol> GetComparableMembers(ITypeSymbol typeSymbol)
    {
        if (typeSymbol.TypeKind == Interface)
        {
            foreach (var memberSymbol in DelegationMemberProvider.GetMembersIncludingBaseTypes(typeSymbol))
            {
                if (!memberSymbol.IsStatic)
                {
                    yield return memberSymbol;
                }
            }

            yield break;
        }

        foreach (var memberSymbol in GetImplementationCandidates(typeSymbol))
        {
            if (!memberSymbol.IsStatic)
            {
                yield return memberSymbol;
            }
        }
    }
}
