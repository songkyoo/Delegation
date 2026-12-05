using Macaron.Delegation;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Macaron.InterfaceDelegation;

internal static class ImplementContextFactory
{
    public static GenerationAnalysisResult<ImplementGenerationContext> Create(
        AttributeData attributeData,
        ISymbol declaredSymbol,
        Compilation compilation,
        CancellationToken cancellationToken = default
    )
    {
        var constructorArguments = attributeData.ConstructorArguments;

        if (declaredSymbol is IPropertySymbol { Type.IsValueType: true })
        {
            var diagnostic = ImplementDiagnostics.CreateValueTypePropertyCannotBeDelegated(
                declaredSymbol.Locations.FirstOrDefault(),
                declaredSymbol.Name
            );

            return new GenerationAnalysisResult<ImplementGenerationContext>(
                Context: null,
                Diagnostics: ImmutableArray.Create(diagnostic)
            );
        }

        var declaredTypeSymbol = DelegationTargetSymbol.GetDeclaredType(declaredSymbol);
        var suppliedTypeSymbol = constructorArguments[0].Value;
        var interfaceTypeSymbol = suppliedTypeSymbol == null
            ? GetInferredInterfaceType(declaredTypeSymbol)
            : suppliedTypeSymbol as INamedTypeSymbol;

        if (interfaceTypeSymbol is not { TypeKind: TypeKind.Interface, IsUnboundGenericType: false })
        {
            var location = suppliedTypeSymbol == null
                ? attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation()
                : AttributeArgumentReader.GetFirstArgumentLocation(attributeData);
            var diagnostic = ImplementDiagnostics.CreateInvalidImplementationTarget(
                location,
                suppliedTypeSymbol ?? declaredTypeSymbol
            );

            return new GenerationAnalysisResult<ImplementGenerationContext>(
                Context: null,
                Diagnostics: ImmutableArray.Create(diagnostic)
            );
        }

        var contractDiagnostics = CreateContractDiagnostics(
            attributeData,
            declaredTypeSymbol,
            interfaceTypeSymbol,
            declaredSymbol.ContainingType,
            compilation,
            out var structuralImplementation,
            cancellationToken
        );

        if (!contractDiagnostics.IsEmpty)
        {
            return new GenerationAnalysisResult<ImplementGenerationContext>(null, contractDiagnostics);
        }

        return new GenerationAnalysisResult<ImplementGenerationContext>(
            Context: new ImplementGenerationContext(
                Attribute: attributeData,
                DeclaredSymbol: declaredSymbol,
                DelegationTypeSymbol: interfaceTypeSymbol,
                Mode: GetImplementationMode(attributeData),
                StructuralImplementation: structuralImplementation
            ),
            Diagnostics: ImmutableArray<Diagnostic>.Empty
        );
    }

    private static INamedTypeSymbol? GetInferredInterfaceType(ITypeSymbol declaredTypeSymbol)
    {
        return declaredTypeSymbol switch
        {
            INamedTypeSymbol { TypeKind: TypeKind.Interface } interfaceType => interfaceType,
            INamedTypeSymbol { Interfaces.Length: 1 } targetType => targetType.Interfaces[0],
            _ => null,
        };
    }

    private static ImmutableArray<Diagnostic> CreateContractDiagnostics(
        AttributeData attributeData,
        ITypeSymbol targetTypeSymbol,
        INamedTypeSymbol interfaceTypeSymbol,
        INamedTypeSymbol containingTypeSymbol,
        Compilation compilation,
        out CompatibleImplementationChecker? structuralImplementation,
        CancellationToken cancellationToken
    )
    {
        if (MemberComparisonHelper.ImplementsInterface(targetTypeSymbol, interfaceTypeSymbol))
        {
            structuralImplementation = null;
            return ImmutableArray<Diagnostic>.Empty;
        }

        var builder = ImmutableArray.CreateBuilder<Diagnostic>();
        var location = AttributeArgumentReader.GetFirstArgumentLocation(attributeData) ??
            attributeData.ApplicationSyntaxReference?.GetSyntax().GetLocation();

        structuralImplementation = MemberComparisonHelper.CreateCompatibleImplementationChecker(
            typeSymbol: targetTypeSymbol,
            isAccessible: memberSymbol => compilation.IsSymbolAccessibleWithin(
                symbol: memberSymbol,
                within: containingTypeSymbol,
                throughType: targetTypeSymbol
            )
        );

        foreach (var interfaceMember in DelegationMemberProvider.GetMembersIncludingBaseTypes(interfaceTypeSymbol))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!ImplementMemberRules.IsSupportedInterfaceMember(interfaceMember))
            {
                continue;
            }

            if (!MemberComparisonHelper.ImplementsInterface(targetTypeSymbol, interfaceMember.ContainingType)
                && !structuralImplementation.HasImplementation(interfaceMember)
            )
            {
                builder.Add(ImplementDiagnostics.CreateImplementMemberNotImplemented(
                    location,
                    targetTypeSymbol,
                    interfaceMember
                ));
            }
        }

        return builder.ToImmutable();
    }

    private static ImplementationMode GetImplementationMode(AttributeData attributeData)
    {
        var mode = attributeData.NamedArguments
            .FirstOrDefault(static argument => argument.Key == nameof(ImplementAttribute.Mode))
            .Value.Value;

        if (mode is null)
        {
            return ImplementationMode.Auto;
        }

        return (ImplementationMode)mode switch
        {
            var value and ImplementationMode.Auto => value,
            var value and ImplementationMode.Explicit => value,
            _ => ImplementationMode.Implicit,
        };
    }
}
