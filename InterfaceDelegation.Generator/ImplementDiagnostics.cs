using Microsoft.CodeAnalysis;

namespace Macaron.InterfaceDelegation;

internal static class ImplementDiagnostics
{
    private static readonly DiagnosticDescriptor ContainingTypeMustBePartialRule = new(
        id: "MAID0001",
        title: "Implement requires a partial containing type",
        messageFormat: "Type '{0}' must be declared partial to use Implement",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor InvalidImplementationTargetRule = new(
        id: "MAID0002",
        title: "Implement attribute cannot determine an interface type",
        messageFormat: "Cannot determine an interface for the Implement attribute from '{0}'. Specify a non-generic or constructed generic interface, or omit the type only when the target has exactly one directly implemented interface.",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ValueTypePropertyCannotBeDelegatedRule = new(
        id: "MAID0003",
        title: "Value type property cannot be delegated",
        messageFormat: "Property '{0}' is of a value type and cannot be delegated using Implement",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor DuplicateDelegationTargetRule = new(
        id: "MAID0004",
        title: "Duplicate Implement target",
        messageFormat: "The interface '{0}' is delegated more than once in the same type",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ImplementMemberNotImplementedRule = new(
        id: "MAID0005",
        title: "Implement target does not implement an interface member",
        messageFormat: "The target type '{0}' does not implement interface member '{1}' required by Implement",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ConflictingOverrideRule = new(
        id: "MAID0006",
        title: "Multiple delegation candidates for an abstract member",
        messageFormat: "Cannot select one delegation for the override of '{0}' from {1}. Write the override explicitly.",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ConflictingImplicitDelegationRule = new(
        id: "MAID0007",
        title: "Conflicting implicit interface delegation",
        messageFormat: "Cannot generate a single public implementation of '{0}' for {1}. Provide the implementation or use explicit delegation.",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ConflictingExplicitDelegationRule = new(
        id: "MAID0008",
        title: "Conflicting delegation for one interface member",
        messageFormat: "Cannot select one explicit implementation of '{0}' from {1}. Use a single delegation target or provide the implementation.",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    public static Diagnostic CreateContainingTypeMustBePartial(Location? location, INamedTypeSymbol containingType)
    {
        return Diagnostic.Create(
            descriptor: ContainingTypeMustBePartialRule,
            location,
            messageArgs:
            [
                containingType.ToDisplayString(),
            ]
        );
    }

    public static Diagnostic CreateInvalidImplementationTarget(Location? location, object targetType)
    {
        return Diagnostic.Create(
            descriptor: InvalidImplementationTargetRule,
            location,
            messageArgs:
            [
                targetType,
            ]
        );
    }

    public static Diagnostic CreateValueTypePropertyCannotBeDelegated(Location? location, string propertyName)
    {
        return Diagnostic.Create(
            descriptor: ValueTypePropertyCannotBeDelegatedRule,
            location,
            messageArgs:
            [
                propertyName,
            ]
        );
    }

    public static Diagnostic CreateDuplicateDelegationTarget(Location? location, ITypeSymbol interfaceType)
    {
        return Diagnostic.Create(
            descriptor: DuplicateDelegationTargetRule,
            location,
            messageArgs:
            [
                interfaceType,
            ]
        );
    }

    public static Diagnostic CreateImplementMemberNotImplemented(
        Location? location,
        ITypeSymbol targetType,
        ISymbol interfaceMember
    )
    {
        return Diagnostic.Create(
            descriptor: ImplementMemberNotImplementedRule,
            location,
            messageArgs:
            [
                targetType.ToDisplayString(),
                interfaceMember.ToDisplayString(),
            ]
        );
    }

    public static Diagnostic CreateConflictingOverride(
        Location? location,
        string memberName,
        string candidateDescriptions
    )
    {
        return Diagnostic.Create(
            descriptor: ConflictingOverrideRule,
            location,
            messageArgs:
            [
                memberName,
                candidateDescriptions,
            ]
        );
    }

    public static Diagnostic CreateConflictingImplicitDelegation(
        Location? location,
        string memberName,
        string candidateDescriptions
    )
    {
        return Diagnostic.Create(
            descriptor: ConflictingImplicitDelegationRule,
            location,
            messageArgs:
            [
                memberName,
                candidateDescriptions,
            ]
        );
    }

    public static Diagnostic CreateConflictingExplicitDelegation(
        Location? location,
        string memberName,
        string candidateDescriptions
    )
    {
        return Diagnostic.Create(
            descriptor: ConflictingExplicitDelegationRule,
            location,
            messageArgs:
            [
                memberName,
                candidateDescriptions,
            ]
        );
    }
}
