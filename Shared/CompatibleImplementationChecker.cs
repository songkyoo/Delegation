using Microsoft.CodeAnalysis;

namespace Macaron.Delegation;

internal sealed class CompatibleImplementationChecker(
    MemberImplementationIndex implementationIndex,
    Func<ISymbol, bool>? isAccessible = null
)
{
    public bool HasImplementation(ISymbol interfaceMemberSymbol)
    {
        return FindImplicitImplementation(interfaceMemberSymbol) != null
            || implementationIndex.HasExplicit(interfaceMemberSymbol);
    }

    public ISymbol? FindImplicitImplementation(ISymbol interfaceMemberSymbol)
    {
        var implementation = implementationIndex.FindImplicit(
            interfaceMemberSymbol,
            interfaceMemberSymbol.Name,
            MethodReturnTypeComparison.Match
        );

        return implementation != null && HasAccessibleAccessors(interfaceMemberSymbol, implementation)
            ? implementation
            : null;
    }

    private bool HasAccessibleAccessors(ISymbol contract, ISymbol implementation)
    {
        if (contract is not IPropertySymbol property || implementation is not IPropertySymbol targetProperty)
        {
            return true;
        }

        return (property.GetMethod == null || IsAccessible(targetProperty.GetMethod))
            && (property.SetMethod == null || IsAccessible(targetProperty.SetMethod));
    }

    private bool IsAccessible(IMethodSymbol? accessor)
    {
        return accessor != null && (isAccessible == null || isAccessible(accessor));
    }
}
