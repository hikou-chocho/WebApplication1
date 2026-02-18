namespace WpfApp1.Mcp;

public static class SampleTools
{
    [McpTool("2‚Â‚Ì®”‚ð‘«‚µŽZ‚µ‚Ü‚·B")]
    public static int Add(
        [McpParam("1‚Â–Ú‚Ì®”")] int a,
        [McpParam("2‚Â–Ú‚Ì®”")] int b) => a + b;

    [McpTool("•¶Žš—ñ‚ð‘å•¶Žš‚É•ÏŠ·‚µ‚Ü‚·B")]
    public static string ToUpper(
        [McpParam("•ÏŠ·‚·‚é•¶Žš—ñ")] string input) => input.ToUpper();
}
