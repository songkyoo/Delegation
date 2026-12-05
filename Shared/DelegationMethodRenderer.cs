using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

using static Macaron.Delegation.MethodSignatureGenerationHelper;
using static Microsoft.CodeAnalysis.SymbolDisplayFormat;
using static Microsoft.CodeAnalysis.SymbolDisplayMiscellaneousOptions;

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
        var genericParameterNames = methodSymbol.TypeParameters.Length > 0
            ? string.Join(", ", methodSymbol.TypeParameters.Select(static symbol => symbol.Name))
            : "";
        var returnType = methodSymbol.ReturnType.ToDisplayString(FullyQualifiedFormat.WithMiscellaneousOptions(
            IncludeNullableReferenceTypeModifier | UseSpecialTypes
        ));
        var genericParameters = genericParameterNames.Length > 0 ? $"<{genericParameterNames}>" : "";
        var parameters = string.Join(", ", methodSymbol.Parameters.Select(GetParameterString));
        var arguments = string.Join(", ", methodSymbol.Parameters.Select(GetArgumentString));

        AddSpacer(builder);
        builder.Add($"{context.AccessibilityText}{context.OverrideModifier}{returnType} {context.ExplicitInterfacePrefix}{symbolName}{genericParameters}({parameters})");

        foreach (var typeParameter in methodSymbol.TypeParameters)
        {
            var constraint = context.MemberContext.Declaration is ImplicitDelegationMemberDeclaration
                ? GetTypeParameterConstraintClause(typeParameter)
                : GetInheritedTypeParameterConstraintClause(typeParameter);

            if (constraint.Length > 0)
            {
                builder.Add($"{Space}{constraint}");
            }
        }

        context.DispatchRenderer.RenderMethod(
            returnType,
            methodName: methodSymbol.Name,
            genericParameters,
            parameters,
            arguments,
            builder
        );
    }

    private static string GetInheritedTypeParameterConstraintClause(ITypeParameterSymbol typeParameter)
    {
        // 명시적 구현과 override는 제약을 상속하며, class 또는 struct는 T? 표기의 해석에 사용할 수 있다.
        return typeParameter switch
        {
            {
                    HasReferenceTypeConstraint: true,
                    ReferenceTypeConstraintNullableAnnotation: NullableAnnotation.Annotated
            } =>
                $"where {typeParameter.Name} : class?",

            { HasReferenceTypeConstraint: true } =>
                $"where {typeParameter.Name} : class",

            { HasValueTypeConstraint: true } =>
                $"where {typeParameter.Name} : struct",

            _ =>
                "",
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
