namespace WpfApp1.Mcp;

/// <summary>MCPツールとして公開するメソッドに付与する属性</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class McpToolAttribute(string description) : Attribute
{
    public string Description { get; } = description;
}

/// <summary>パラメータの説明を付与する属性</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class McpParamAttribute(string description) : Attribute
{
    public string Description { get; } = description;
}
