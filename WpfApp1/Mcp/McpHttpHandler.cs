using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;

namespace WpfApp1.Mcp;

/// <summary>
/// JSON-RPC 2.0 over HTTP のリクエストを受け取り、MCP (Model Context Protocol) の
/// メソッドディスパッチと応答生成を担うハンドラー。
/// </summary>
public sealed class McpHttpHandler(McpToolRegistry registry)
{
    /// <summary>
    /// JSON シリアライズ時のオプション。
    /// PropertyNamingPolicy = null にすることで、C# プロパティ名をそのままキー名として出力する
    /// （キャメルケース変換などを行わない）。
    /// </summary>
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = null
    };

    /// <summary>
    /// HTTP リクエストボディを JSON-RPC 2.0 メッセージとしてパースし、
    /// 対応するメソッドを実行して結果を JSON-RPC 2.0 レスポンスとして返す。
    /// </summary>
    public async Task<IResult> HandleAsync(HttpRequest request)
    {
        // ── ① リクエストボディのパース ──────────────────────────────────────────
        // JsonDocument は IDisposable のため using で確実に解放する。
        // request.Body は一度しか読めないストリームであり、ParseAsync は非同期で完全に読み込む。
        using var doc = await JsonDocument.ParseAsync(request.Body);
        var root = doc.RootElement;

        // JSON-RPC 2.0 仕様: "method" フィールドは必須。
        // GetString() が null を返す場合（ValueKind が Null など）は空文字列にフォールバックする。
        var method = root.GetProperty("method").GetString() ?? "";

        // ── ② 通知（Notification）の判定 ──────────────────────────────────────
        // JSON-RPC 2.0 仕様では "id" フィールドが存在しないメッセージを「通知」と定義しており、
        // サーバーはレスポンスを返してはならない。
        // 例: "notifications/initialized" など MCP の初期化完了通知が該当する。
        if (!root.TryGetProperty("id", out var idElement))
        {
            return Results.NoContent(); // 204 No Content: 応答本文なし
        }

        // ── ③ id フィールドの JsonNode 変換 ────────────────────────────────────
        // JSON-RPC 2.0 仕様では id は「数値・文字列・null」のいずれかを許容する。
        // JsonNode は DOM ツリーの一部として管理されるため、単一の JsonObject にしか
        // 追加できない（2つの JsonObject に同じ JsonNode インスタンスを追加すると例外）。
        // そのため、成功レスポンスとエラーレスポンスのそれぞれで独立したインスタンスを
        // 生成できるよう、ローカル関数として定義して呼び出すたびに新規生成する。
        //
        // ・Number の場合: TryGetInt64 で整数として取得を試みる。
        //   失敗した場合（小数など）は GetDouble にフォールバックする。
        // ・String の場合: そのまま文字列として保持する。
        // ・それ以外（Null / 未定義など）: null を返す（JSON の null として出力される）。
        JsonNode? BuildIdNode() => idElement.ValueKind switch
        {
            JsonValueKind.Number => idElement.TryGetInt64(out var i)
                ? JsonValue.Create(i)
                : JsonValue.Create(idElement.GetDouble()),
            JsonValueKind.String => JsonValue.Create(idElement.GetString()),
            _                   => null   // JsonValueKind.Null など → JSON null として出力
        };

        // ── ④ メソッドディスパッチと応答生成 ───────────────────────────────────
        try
        {
            // method 文字列に応じて処理を分岐し、result オブジェクトを生成する。
            // NotSupportedException を投げると ⑤ のエラーハンドリングに移行する。
            object result = method switch
            {
                // MCP ハンドシェイク: プロトコルバージョン・機能・サーバー情報を返す
                "initialize" => new
                {
                    protocolVersion = "2024-11-05",
                    capabilities    = new { tools = new { } },
                    serverInfo      = new { name = "WpfMcpServer", version = "1.0.0" }
                },

                // 登録済みツール一覧を返す
                "tools/list" => registry.BuildToolsList(),

                // 指定ツールを引数付きで呼び出す
                // params.name: ツール名, params.arguments: ツールへの引数 (JsonElement)
                "tools/call" => registry.CallTool(
                    root.GetProperty("params").GetProperty("name").GetString()!,
                    root.GetProperty("params").GetProperty("arguments")),

                // 未知のメソッドはエラーとして扱う
                _ => throw new NotSupportedException($"Unknown method: {method}")
            };

            // result を先に JsonNode へシリアライズしてから JsonObject を組み立てる。
            // 理由: JsonNode インスタンスは単一の親ノードにしか属せないため、
            //       id と result を同一の JsonObject に追加する前にそれぞれを
            //       新規インスタンスとして生成しておく必要がある。
            // BuildIdNode() を直接使用し、毎回新しい JsonNode を生成している点に注意。
            var resultNode = JsonSerializer.SerializeToNode(result, _jsonOptions);
            var response = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"]      = BuildIdNode(),   // ③ で定義したローカル関数で新規生成
                ["result"]  = resultNode
            };

            // Content-Type: application/json で応答する（ステータスコードは 200 OK）
            return Results.Content(response.ToJsonString(), "application/json");
        }
        catch (Exception ex)
        {
            // ── ⑤ エラーレスポンス ────────────────────────────────────────────
            // JSON-RPC 2.0 仕様に従い "error" フィールドを含むレスポンスを返す。
            // code -32603 は "Internal error"（サーバー内部エラー）を示す標準エラーコード。
            // id には元のリクエストの id をそのまま返す（BuildIdNode() で新規生成）。
            var errResponse = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"]      = BuildIdNode(),   // ③ で定義したローカル関数で新規生成
                ["error"]   = new JsonObject
                {
                    ["code"]    = -32603,       // JSON-RPC 標準: Internal error
                    ["message"] = ex.Message
                }
            };

            return Results.Content(errResponse.ToJsonString(), "application/json");
        }
    }
}
