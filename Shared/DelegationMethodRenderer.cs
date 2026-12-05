using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

using static Macaron.Delegation.MethodSignatureGenerationHelper;
using static Macaron.Delegation.SourceGenerationHelper;

namespace Macaron.Delegation;

internal static class DelegationMethodRenderer
{
    private const string Space = "    ";

    public static void Render(
        DelegationRenderingContext context,
        IMethodSymbol methodSymbol,
        ImmutableArray<string>.Builder builder
    )
    {
        var symbolName = context.MemberContext.SymbolName;
        var renamedTypeParameters = RenameShadowingTypeParameters(context, methodSymbol);
        var typeParameterNames = methodSymbol
            .TypeParameters
            .Select(parameter => GetTypeParameterName(parameter, renamedTypeParameters))
            .ToImmutableArray();
        var genericParameters = FormatTypeParameterList(typeParameterNames);

        var returnType = GetTypeString(methodSymbol.ReturnType, renamedTypeParameters);
        var parameters = string.Join(", ", methodSymbol.Parameters.Select(parameter =>
        {
            return GetParameterString(parameter, renamedTypeParameters);
        }));
        var arguments = string.Join(", ", methodSymbol.Parameters.Select(GetArgumentString));

        AddSpacer(builder);
        builder.Add($"{context.AccessibilityText}{context.OverrideModifier}{returnType} {context.ExplicitInterfacePrefix}{symbolName}{genericParameters}({parameters})");

        foreach (var typeParameter in methodSymbol.TypeParameters)
        {
            var constraint = context.MemberContext.Declaration is ImplicitDelegationMemberDeclaration
                ? GetTypeParameterConstraintClause(typeParameter, renamedTypeParameters)
                : GetInheritedTypeParameterConstraintClause(
                    typeParameter,
                    name: GetTypeParameterName(typeParameter, renamedTypeParameters)
                );

            if (constraint.Length > 0)
            {
                builder.Add($"{Space}{constraint}");
            }
        }

        context.DispatchRenderer.RenderMethod(
            returnType,
            methodName: methodSymbol.Name,
            typeParameterNames,
            parameters,
            arguments,
            builder
        );
    }

    private static IReadOnlyDictionary<ITypeParameterSymbol, string>? RenameShadowingTypeParameters(
        DelegationRenderingContext context,
        IMethodSymbol method
    )
    {
        if (method.TypeParameters.IsEmpty)
        {
            return null;
        }

        var occupiedNames = new HashSet<string>(
            collection: GetEnclosingTypeParameterNames(context.TargetSymbol.ContainingType),
            comparer: StringComparer.Ordinal
        )
        {
            context.TargetSymbol.Name,
            context.MemberContext.SymbolName,
        };
        var shadowingParameters = method.TypeParameters.Where(parameter => occupiedNames.Contains(parameter.Name)).ToArray();

        if (shadowingParameters.Length == 0)
        {
            return null;
        }

        occupiedNames.UnionWith(method.TypeParameters.Select(static parameter => parameter.Name));
        occupiedNames.UnionWith(method.Parameters.Select(static parameter => parameter.Name));

        var renamed = new Dictionary<ITypeParameterSymbol, string>(SymbolEqualityComparer.Default);

        foreach (var parameter in shadowingParameters)
        {
            var name = GetAvailableName(parameter.Name, occupiedNames);

            renamed.Add(parameter, name);
            occupiedNames.Add(name);
        }

        return renamed;
    }

    private static string GetInheritedTypeParameterConstraintClause(ITypeParameterSymbol typeParameter, string name)
    {
        // 명시적 구현과 override는 제약을 상속하며, class 또는 struct는 T? 표기의 해석에 사용할 수 있다.
        var parameterName = EscapeTypeParameterName(name);

        return typeParameter switch
        {
            {
                HasReferenceTypeConstraint: true,
                ReferenceTypeConstraintNullableAnnotation: NullableAnnotation.Annotated
            } => $"where {parameterName} : class?",
            { HasReferenceTypeConstraint: true } => $"where {parameterName} : class",
            { HasValueTypeConstraint: true } => $"where {parameterName} : struct",
            _ => "",
        };
    }

    private static void AddSpacer(ImmutableArray<string>.Builder builder)
    {
        if (builder.Count > 0)
        {
            builder.Add("");
        }
    }
}
