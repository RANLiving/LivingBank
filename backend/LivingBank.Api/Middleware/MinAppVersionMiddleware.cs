namespace LivingBank.Api.Middleware;

/// <summary>
/// Recusa (426) pedidos da app Android/iOS com versão anterior a "Mobile:MinVersion".
/// A app envia o cabeçalho X-App-Version (AAAA.MM.DD-n). Sem cabeçalho (web) ou sem
/// MinVersion configurada, não bloqueia nada.
/// </summary>
public class MinAppVersionMiddleware(RequestDelegate next, IConfiguration configuration)
{
    public const string HeaderName = "X-App-Version";

    public async Task InvokeAsync(HttpContext context)
    {
        var minVersion = configuration["Mobile:MinVersion"];
        var clientVersion = context.Request.Headers[HeaderName].ToString();

        if (!string.IsNullOrWhiteSpace(minVersion)
            && !string.IsNullOrWhiteSpace(clientVersion)
            && Compare(clientVersion, minVersion) < 0)
        {
            context.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(
                System.Text.Json.JsonSerializer.Serialize(new { error = "Atualiza a app para continuar.", minVersion }));
            return;
        }

        await next(context);
    }

    /// <summary>Compara AAAA.MM.DD-n. &lt;0 se a for mais antiga que b.</summary>
    public static int Compare(string a, string b)
    {
        static long[] Parse(string v)
        {
            var parts = v.Trim().Split('-');
            var date = parts[0].Split('.').Select(p => long.TryParse(p, out var n) ? n : 0).ToList();
            var build = parts.Length > 1 && long.TryParse(parts[1], out var bn) ? bn : 0;
            date.Add(build);
            return date.ToArray();
        }

        var pa = Parse(a);
        var pb = Parse(b);
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            var x = i < pa.Length ? pa[i] : 0;
            var y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }
}
