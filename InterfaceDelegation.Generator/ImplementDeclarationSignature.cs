using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

using static Macaron.Delegation.MemberComparisonHelper;

namespace Macaron.InterfaceDelegation;

internal static class ImplementDeclarationSignature
{
    public static bool OverloadsCollide(ISymbol left, ISymbol right)
    {
        return (left, right) switch
        {
            (IMethodSymbol first, IMethodSymbol second) when first.Arity == second.Arity =>
                MatchParameters(first.Parameters, second.Parameters, distinguishRefKinds: false),
            (IPropertySymbol first, IPropertySymbol second) =>
                MatchParameters(first.Parameters, second.Parameters, distinguishRefKinds: false),
            _ => false,
        };
    }

    public static bool CanShareImplementation(ISymbol left, ISymbol right)
    {
        var comparer = SymbolEqualityComparer.Default;
        if (comparer.Equals(left, right))
        {
            return true;
        }

        switch (left, right)
        {
            case (IMethodSymbol first, IMethodSymbol second) when first.Arity == second.Arity:
            {
                return MatchSignatureTypes(first.ReturnType, second.ReturnType)
                    && first.RefKind == second.RefKind
                    && MatchParameters(first.Parameters, second.Parameters, distinguishRefKinds: true)
                    && MatchConstraints(first.TypeParameters, second.TypeParameters);
            }
            case (IPropertySymbol first, IPropertySymbol second):
            {
                return first.IsIndexer == second.IsIndexer
                    && first.RefKind == second.RefKind
                    && MatchSignatureTypes(first.Type, second.Type)
                    && MatchParameters(first.Parameters, second.Parameters, distinguishRefKinds: true);
            }
            case (IEventSymbol first, IEventSymbol second):
            {
                return MatchSignatureTypes(first.Type, second.Type);
            }
            default:
            {
                return false;
            }
        }
    }

    private static bool MatchParameters(
        ImmutableArray<IParameterSymbol> first,
        ImmutableArray<IParameterSymbol> second,
        bool distinguishRefKinds
    )
    {
        if (first.Length != second.Length)
        {
            return false;
        }

        for (var i = 0; i < first.Length; i++)
        {
            var left = first[i];
            var right = second[i];
            var matchingRefKind = distinguishRefKinds
                ? left.RefKind == right.RefKind
                : (left.RefKind == RefKind.None) == (right.RefKind == RefKind.None);
            if (!matchingRefKind || !MatchSignatureTypes(left.Type, right.Type))
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchConstraints(
        ImmutableArray<ITypeParameterSymbol> first,
        ImmutableArray<ITypeParameterSymbol> second
    )
    {
        for (var i = 0; i < first.Length; i++)
        {
            var left = first[i];
            var right = second[i];
            if (left.HasConstructorConstraint != right.HasConstructorConstraint
                || left.HasReferenceTypeConstraint != right.HasReferenceTypeConstraint
                || left.HasValueTypeConstraint != right.HasValueTypeConstraint
                || left.HasUnmanagedTypeConstraint != right.HasUnmanagedTypeConstraint
                || left.HasNotNullConstraint != right.HasNotNullConstraint
                || left.ReferenceTypeConstraintNullableAnnotation != right.ReferenceTypeConstraintNullableAnnotation
                || left.ConstraintTypes.Length != right.ConstraintTypes.Length
                || left.ConstraintTypes.Any(type => !right.ConstraintTypes.Any(candidate => MatchSignatureTypes(type, candidate)))
            )
            {
                return false;
            }
        }

        return true;
    }
}
