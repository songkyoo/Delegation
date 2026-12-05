using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

using static Macaron.Delegation.MethodSignatureGenerationHelper;
using static Macaron.Delegation.SourceGenerationHelper;

namespace Macaron.Delegation;

internal sealed class ConstrainedFieldDelegationDispatchRenderer : DelegationDispatchRenderer
{
    private readonly string _interfaceType;
    private readonly string _targetName;
    private readonly HashSet<string> _namesInScope;
    private readonly string _accessorTypeParameterName;
    private readonly string _accessorReceiverName;

    public ConstrainedFieldDelegationDispatchRenderer(
        ConstrainedFieldDelegationDispatch dispatch,
        INamedTypeSymbol containingType,
        ISymbol? generatedMember
    )
    {
        _interfaceType = dispatch.InterfaceTypeSymbol.ToDisplayString(QualifiedTypeFormat);
        _targetName = dispatch.TargetName;
        _namesInScope = new HashSet<string>(
            collection: GetEnclosingTypeParameterNames(containingType),
            comparer: StringComparer.Ordinal
        )
        {
            _targetName,
        };

        var parameters = generatedMember switch
        {
            IMethodSymbol method => method.Parameters,
            IPropertySymbol property => property.Parameters,
            _ => ImmutableArray<IParameterSymbol>.Empty,
        };

        _namesInScope.UnionWith(parameters.Select(static parameter => parameter.Name));

        _accessorTypeParameterName = GetAvailableName("__TImpl", _namesInScope);
        _accessorReceiverName = GetAvailableName("__impl", _namesInScope);
    }

    public override void RenderMethod(
        string returnType,
        string methodName,
        ImmutableArray<string> typeParameterNames,
        string parameters,
        string arguments,
        ImmutableArray<string>.Builder builder
    )
    {
        var namesInScope = new HashSet<string>(_namesInScope, StringComparer.Ordinal);

        namesInScope.UnionWith(typeParameterNames);

        var helperName = GetAvailableName($"__{methodName}", namesInScope);

        namesInScope.Add(helperName);

        var receiverTypeName = GetAvailableName("__T", namesInScope);

        namesInScope.Add(receiverTypeName);

        var receiverName = GetAvailableName("__impl", namesInScope);
        var genericParameters = FormatTypeParameterList(typeParameterNames);

        builder.Add("{");
        builder.Add($"{Space}{(returnType != "void" ? "return " : "")}{helperName}(in {_targetName}{(arguments.Length > 0 ? $", {arguments}" : "")});");
        builder.Add("");
        builder.Add($"{Space}#region Local Functions");
        builder.Add($"{Space}static {returnType} {helperName}<{receiverTypeName}>(in {receiverTypeName} {receiverName}{(parameters.Length > 0 ? $", {parameters}" : "")}) where {receiverTypeName} : {_interfaceType} => {receiverName}.{methodName}{genericParameters}({arguments});");
        builder.Add($"{Space}#endregion");
        builder.Add("}");
    }

    public override void RenderPropertyGetter(
        string propertyType,
        string propertyName,
        ImmutableArray<string>.Builder builder
    )
    {
        var helperName = GetAvailableName("__Get", _namesInScope);

        builder.Add($"{Space}get");
        builder.Add($"{Space}{{");
        builder.Add($"{Space}{Space}return {helperName}(in {_targetName});");
        builder.Add("");
        builder.Add($"{Space}{Space}#region Local Functions");
        builder.Add($"{Space}{Space}static {propertyType} {helperName}<{_accessorTypeParameterName}>(in {_accessorTypeParameterName} {_accessorReceiverName}) where {_accessorTypeParameterName} : {_interfaceType} => {_accessorReceiverName}.{propertyName};");
        builder.Add($"{Space}{Space}#endregion");
        builder.Add($"{Space}}}");
    }

    public override void RenderPropertySetter(
        string propertyType,
        string propertyName,
        ImmutableArray<string>.Builder builder
    )
    {
        var helperName = GetAvailableName("__Set", _namesInScope);

        builder.Add($"{Space}set");
        builder.Add($"{Space}{{");
        builder.Add($"{Space}{Space}{helperName}(in {_targetName}, value);");
        builder.Add("");
        builder.Add($"{Space}{Space}#region Local Functions");
        builder.Add($"{Space}{Space}static void {helperName}<{_accessorTypeParameterName}>(in {_accessorTypeParameterName} {_accessorReceiverName}, {propertyType} value) where {_accessorTypeParameterName} : {_interfaceType} => {_accessorReceiverName}.{propertyName} = value;");
        builder.Add($"{Space}{Space}#endregion");
        builder.Add($"{Space}}}");
    }

    public override void RenderIndexerGetter(
        string propertyType,
        string parameters,
        string arguments,
        ImmutableArray<string>.Builder builder
    )
    {
        var helperName = GetAvailableName("__Get", _namesInScope);

        builder.Add($"{Space}get");
        builder.Add($"{Space}{{");
        builder.Add($"{Space}{Space}return {helperName}(in {_targetName}, {arguments});");
        builder.Add("");
        builder.Add($"{Space}{Space}#region Local Functions");
        builder.Add($"{Space}{Space}static {propertyType} {helperName}<{_accessorTypeParameterName}>(in {_accessorTypeParameterName} {_accessorReceiverName}, {parameters}) where {_accessorTypeParameterName} : {_interfaceType} => {_accessorReceiverName}[{arguments}];");
        builder.Add($"{Space}{Space}#endregion");
        builder.Add($"{Space}}}");
    }

    public override void RenderIndexerSetter(
        string propertyType,
        string parameters,
        string arguments,
        ImmutableArray<string>.Builder builder
    )
    {
        var helperName = GetAvailableName("__Set", _namesInScope);

        builder.Add($"{Space}set");
        builder.Add($"{Space}{{");
        builder.Add($"{Space}{Space}{helperName}(in {_targetName}, {arguments}, value);");
        builder.Add("");
        builder.Add($"{Space}{Space}#region Local Functions");
        builder.Add($"{Space}{Space}static void {helperName}<{_accessorTypeParameterName}>(in {_accessorTypeParameterName} {_accessorReceiverName}, {parameters}, {propertyType} value) where {_accessorTypeParameterName} : {_interfaceType} => {_accessorReceiverName}[{arguments}] = value;");
        builder.Add($"{Space}{Space}#endregion");
        builder.Add($"{Space}}}");
    }

    public override void RenderEvent(
        string eventType,
        string eventName,
        ImmutableArray<string>.Builder builder
    )
    {
        var addHelperName = GetAvailableName("__Add", _namesInScope);
        var removeHelperName = GetAvailableName("__Remove", _namesInScope);

        builder.Add($"{Space}add");
        builder.Add($"{Space}{{");
        builder.Add($"{Space}{Space}{addHelperName}(in {_targetName}, value);");
        builder.Add("");
        builder.Add($"{Space}{Space}#region Local Functions");
        builder.Add($"{Space}{Space}static void {addHelperName}<{_accessorTypeParameterName}>(in {_accessorTypeParameterName} {_accessorReceiverName}, {eventType} value) where {_accessorTypeParameterName} : {_interfaceType} => {_accessorReceiverName}.{eventName} += value;");
        builder.Add($"{Space}{Space}#endregion");
        builder.Add($"{Space}}}");
        builder.Add($"{Space}remove");
        builder.Add($"{Space}{{");
        builder.Add($"{Space}{Space}{removeHelperName}(in {_targetName}, value);");
        builder.Add("");
        builder.Add($"{Space}{Space}#region Local Functions");
        builder.Add($"{Space}{Space}static void {removeHelperName}<{_accessorTypeParameterName}>(in {_accessorTypeParameterName} {_accessorReceiverName}, {eventType} value) where {_accessorTypeParameterName} : {_interfaceType} => {_accessorReceiverName}.{eventName} -= value;");
        builder.Add($"{Space}{Space}#endregion");
        builder.Add($"{Space}}}");
    }
}
