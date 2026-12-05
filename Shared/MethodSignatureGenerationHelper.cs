using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

using static Macaron.Delegation.SourceGenerationHelper;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFacts;
using static Microsoft.CodeAnalysis.CSharp.SyntaxKind;

namespace Macaron.Delegation;

internal static class MethodSignatureGenerationHelper
{
    public static string GetParameterString(IParameterSymbol parameterSymbol)
    {
        return GetParameterString(parameterSymbol, renamedTypeParameters: null);
    }

    public static string GetParameterString(
        IParameterSymbol parameterSymbol,
        IReadOnlyDictionary<ITypeParameterSymbol, string>? renamedTypeParameters
    )
    {
        var modifiersString = GetParameterModifierString(parameterSymbol);
        var typeString = GetTypeString(parameterSymbol.Type, renamedTypeParameters);
        var nameString = parameterSymbol.Name;
        var defaultValueString = GetParameterDefaultValueString(parameterSymbol, renamedTypeParameters);

        return $"{modifiersString}{typeString} {nameString}{defaultValueString}";
    }

    public static string GetArgumentString(IParameterSymbol parameterSymbol)
    {
        var prefix = parameterSymbol.RefKind switch
        {
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            RefKind.In => "in ",
            _ => ""
        };

        return $"{prefix}{parameterSymbol.Name}";
    }

    public static string GetTypeParameterConstraintClause(
        ITypeParameterSymbol typeParameter,
        IReadOnlyDictionary<ITypeParameterSymbol, string>? renamedTypeParameters
    )
    {
        var constraints = new List<string>();

        if (typeParameter.HasReferenceTypeConstraint)
        {
            constraints.Add(typeParameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated
                ? "class?"
                : "class"
            );
        }

        if (typeParameter.HasUnmanagedTypeConstraint)
        {
            constraints.Add("unmanaged");
        }

        if (typeParameter.HasValueTypeConstraint)
        {
            constraints.Add("struct");
        }

        for (var i = 0; i < typeParameter.ConstraintTypes.Length; i++)
        {
            var constraintType = typeParameter.ConstraintTypes[i];
            var annotation = typeParameter.ConstraintNullableAnnotations[i];

            constraints.Add(GetTypeString(constraintType.WithNullableAnnotation(annotation), renamedTypeParameters));
        }

        if (typeParameter.HasConstructorConstraint)
        {
            constraints.Add("new()");
        }

        if (typeParameter.HasNotNullConstraint)
        {
            constraints.Add("not null");
        }

        var name = EscapeTypeParameterName(GetTypeParameterName(typeParameter, renamedTypeParameters));

        return constraints.Count == 0 ? "" : $"where {name} : {string.Join(", ", constraints)}";
    }

    public static string GetTypeString(
        ITypeSymbol type,
        IReadOnlyDictionary<ITypeParameterSymbol, string>? renamedTypeParameters
    )
    {
        if (renamedTypeParameters == null)
        {
            return type.ToDisplayString(QualifiedTypeFormat);
        }

        return string.Concat(type.ToDisplayParts(QualifiedTypeFormat).Select(part =>
        {
            // 바깥 타입과 메서드의 타입 매개변수는 같은 이름으로 표시될 수 있으므로 심볼을 비교한다.
            return part is
                {
                    Kind: SymbolDisplayPartKind.TypeParameterName,
                    Symbol: ITypeParameterSymbol typeParameter,

                }
                && renamedTypeParameters.TryGetValue(typeParameter, out var name)
                ? EscapeTypeParameterName(name)
                : part.ToString();
        }));
    }

    public static string GetTypeParameterName(
        ITypeParameterSymbol typeParameter,
        IReadOnlyDictionary<ITypeParameterSymbol, string>? renamedTypeParameters
    )
    {
        return renamedTypeParameters != null && renamedTypeParameters.TryGetValue(typeParameter, out var name)
            ? name
            : typeParameter.Name;
    }

    public static string FormatTypeParameterList(ImmutableArray<string> names)
    {
        return names.IsEmpty ? "" : $"<{string.Join(", ", names.Select(EscapeTypeParameterName))}>";
    }

    public static string EscapeTypeParameterName(string name)
    {
        return GetKeywordKind(name) != None || GetContextualKeywordKind(name) != None ? $"@{name}" : name;
    }

    private static string GetParameterModifierString(IParameterSymbol parameterSymbol)
    {
        return parameterSymbol switch
        {
            { RefKind: RefKind.Ref } => "ref ",
            { RefKind: RefKind.Out } => "out ",
            { RefKind: RefKind.In } => "in ",
            { IsParams: true } => "params ",
            _ => "",
        };
    }

    private static string GetParameterDefaultValueString(
        IParameterSymbol parameterSymbol,
        IReadOnlyDictionary<ITypeParameterSymbol, string>? renamedTypeParameters
    )
    {
        if (!parameterSymbol.HasExplicitDefaultValue)
        {
            return "";
        }

        var defaultValue = parameterSymbol.ExplicitDefaultValue;

        if (defaultValue == null)
        {
            var parameterType = parameterSymbol.Type;
            return !parameterType.IsValueType || parameterType.NullableAnnotation == NullableAnnotation.Annotated
                ? " = null"
                : " = default";
        }

        if (parameterSymbol.Type.TypeKind == TypeKind.Enum)
        {
            var enumType = parameterSymbol.Type;
            var fullyQualifiedEnumName = GetTypeString(enumType, renamedTypeParameters);

            foreach (var fieldSymbol in enumType.GetMembers().OfType<IFieldSymbol>())
            {
                if (fieldSymbol.HasConstantValue && fieldSymbol.ConstantValue.Equals(defaultValue))
                {
                    return $" = {fullyQualifiedEnumName}.{fieldSymbol.Name}";
                }
            }

            return $" = ({fullyQualifiedEnumName})({defaultValue})";
        }

        var literalExpression = defaultValue switch
        {
            string value => LiteralExpression(StringLiteralExpression, Literal(value)),
            char value => LiteralExpression(CharacterLiteralExpression, Literal(value)),
            bool value => LiteralExpression(value ? TrueLiteralExpression : FalseLiteralExpression),
            byte value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            sbyte value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            short value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            ushort value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            int value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            uint value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            long value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            ulong value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            float value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            double value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            decimal value => LiteralExpression(NumericLiteralExpression, Literal(value)),
            _ => null,
        };

        return $" = {literalExpression?.ToFullString() ?? "default"}";
    }
}
