using System.Reflection;
using System.Text.Json;

namespace WpfApp1.Mcp;

public sealed class McpToolRegistry
{
    private record ToolEntry(
        string Name,
        string Description,
        MethodInfo Method,
        object? Instance,
        ParameterInfo[] Parameters);

    private readonly Dictionary<string, ToolEntry> _tools = new();

    /// <summary>指定型の [McpTool] 付きメソッドをすべて登録する（static クラス用）</summary>
    public McpToolRegistry Register(Type type)
    {
        foreach (var method in type.GetMethods(
            BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
        {
            var attr = method.GetCustomAttribute<McpToolAttribute>();
            if (attr is null) continue;

            _tools[method.Name] = new ToolEntry(
                method.Name,
                attr.Description,
                method,
                null,
                method.GetParameters());
        }
        return this;
    }

    /// <summary>指定型の [McpTool] 付きメソッドをすべて登録する（インスタンスクラス用）</summary>
    public McpToolRegistry Register<T>(T instance) where T : class
    {
        foreach (var method in typeof(T).GetMethods(
            BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
        {
            var attr = method.GetCustomAttribute<McpToolAttribute>();
            if (attr is null) continue;

            _tools[method.Name] = new ToolEntry(
                method.Name,
                attr.Description,
                method,
                method.IsStatic ? null : instance,
                method.GetParameters());
        }
        return this;
    }

    /// <summary>tools/list レスポンス用オブジェクトを生成</summary>
    public object BuildToolsList() => new
    {
        tools = _tools.Values.Select(t => new
        {
            name        = t.Name,
            description = t.Description,
            inputSchema = BuildSchema(t.Parameters)
        }).ToArray()
    };

    /// <summary>tools/call を実行して結果を返す</summary>
    public object CallTool(string name, JsonElement arguments)
    {
        if (!_tools.TryGetValue(name, out var entry))
            throw new KeyNotFoundException($"Tool '{name}' not found.");

        var invokeArgs = entry.Parameters.Select(p =>
        {
            // バグ2修正: nullable型・デフォルト値付きパラメータは引数省略を許可する
            if (!arguments.TryGetProperty(p.Name!, out var el))
            {
                if (p.HasDefaultValue)
                    return p.DefaultValue;

                var underlying = Nullable.GetUnderlyingType(p.ParameterType);
                if (underlying is not null || !p.ParameterType.IsValueType)
                    return (object?)null;

                throw new ArgumentException($"Missing required parameter: {p.Name}");
            }

            // JSON の null リテラルは null として扱う
            if (el.ValueKind == JsonValueKind.Null)
            {
                if (p.HasDefaultValue) return p.DefaultValue;
                var underlying = Nullable.GetUnderlyingType(p.ParameterType);
                if (underlying is not null || !p.ParameterType.IsValueType)
                    return (object?)null;
                throw new ArgumentException($"Parameter '{p.Name}' cannot be null.");
            }

            return JsonSerializer.Deserialize(el.GetRawText(), p.ParameterType);
        }).ToArray();

        var result = entry.Method.Invoke(entry.Instance, invokeArgs);

        return new
        {
            content = new[] { new { type = "text", text = result?.ToString() ?? "" } }
        };
    }

    private static object BuildSchema(ParameterInfo[] parameters)
    {
        var props = parameters.ToDictionary(
            p => p.Name!,
            p => (object)new
            {
                type        = ToJsonType(p.ParameterType),
                description = p.GetCustomAttribute<McpParamAttribute>()?.Description ?? p.Name!
            });

        return new
        {
            type       = "object",
            properties = props,
            required   = parameters.Select(p => p.Name!).ToArray()
        };
    }

    private static string ToJsonType(Type t) => t switch
    {
        _ when t == typeof(int) || t == typeof(long) || t == typeof(double) => "number",
        _ when t == typeof(bool)   => "boolean",
        _ when t == typeof(string) => "string",
        _                          => "object"
    };
}
