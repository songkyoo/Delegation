using Microsoft.CodeAnalysis;

namespace Macaron.MemberExposure;

internal static class ExposeDiagnostics
{
    private static readonly DiagnosticDescriptor ContainingTypeMustBePartialRule = new(
        id: "MAME0001",
        title: "Expose requires a partial containing type",
        messageFormat: "Type '{0}' must be declared partial to use Expose",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );
    private static readonly DiagnosticDescriptor ExposeMemberNameNotFoundRule = new(
        id: "MAME0002",
        title: "Expose member name was not found",
        messageFormat: "The member '{0}' was not found on '{1}' for Expose option '{2}'",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    public static Diagnostic CreateContainingTypeMustBePartial(Location? location, INamedTypeSymbol containingType)
    {
        return Diagnostic.Create(ContainingTypeMustBePartialRule, location, containingType.ToDisplayString());
    }

    public static Diagnostic CreateExposeMemberNameNotFound(
        Location? location,
        string memberName,
        ITypeSymbol delegationType,
        string parameterName
    )
    {
        return Diagnostic.Create(
            descriptor: ExposeMemberNameNotFoundRule,
            location,
            messageArgs:
            [
                memberName,
                delegationType.ToDisplayString(),
                parameterName
            ]
        );
    }
}
