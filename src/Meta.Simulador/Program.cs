using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;

// Simula a parte da Graph API que o agente usa: envio de mensagens e download de mídia.
// Valida o formato do que o agente manda (como a Meta faria) e guarda tudo para os cenários conferirem.
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var token = app.Configuration["AccessToken"] ?? throw new InvalidOperationException("Configure AccessToken.");
var enviadas = new ConcurrentQueue<JsonObject>();
var midias = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
var sequencia = 0;

bool Autorizado(HttpRequest r) => r.Headers.Authorization.ToString() == $"Bearer {token}";

app.MapPost("/{versao}/{phoneNumberId}/messages", async (string versao, string phoneNumberId, HttpRequest request) =>
{
    if (!Autorizado(request))
        return Erro(401, 190, "Invalid OAuth access token.");

    var corpo = await JsonNode.ParseAsync(request.Body) as JsonObject;
    if (corpo?["messaging_product"]?.GetValue<string>() != "whatsapp")
        return Erro(400, 100, "messaging_product deve ser whatsapp.");

    // "Marcar como lida" não gera mensagem
    if (corpo["status"]?.GetValue<string>() == "read")
    {
        corpo["_versao"] = versao;
        enviadas.Enqueue(corpo);
        return Results.Ok(new { success = true });
    }

    if (corpo["to"] is null && corpo["recipient"] is null)
        return Erro(400, 100, "Informe to (telefone) ou recipient (BSUID).");

    var tipo = corpo["type"]?.GetValue<string>();
    if (tipo is null || corpo[tipo] is null)
        return Erro(400, 100, "Conteúdo da mensagem ausente.");

    if (tipo == "text" && corpo["text"]?["body"]?.GetValue<string>() is { Length: > 4096 })
        return Erro(400, 100, "Texto acima de 4096 caracteres.");

    if (tipo == "interactive" && corpo["interactive"]?["action"]?["buttons"] is JsonArray { Count: > 3 })
        return Erro(400, 131009, "Máximo de 3 botões.");

    var id = $"wamid.SIMULADO{Interlocked.Increment(ref sequencia):D6}";
    corpo["_id"] = id;
    corpo["_versao"] = versao;
    enviadas.Enqueue(corpo);
    return Results.Ok(new { messaging_product = "whatsapp", messages = new[] { new { id } } });
});

// Download de mídia em dois passos, como na Graph API
app.MapGet("/{versao}/{idDaMidia}", (string versao, string idDaMidia, HttpRequest request) =>
    !Autorizado(request) ? Erro(401, 190, "Invalid OAuth access token.")
    : midias.ContainsKey(idDaMidia)
        ? Results.Ok(new { url = $"{request.Scheme}://{request.Host}/arquivos/{idDaMidia}", mime_type = "audio/ogg; codecs=opus", id = idDaMidia })
        : Erro(404, 100, "Mídia não encontrada."));

app.MapGet("/arquivos/{idDaMidia}", (string idDaMidia, HttpRequest request) =>
    !Autorizado(request) ? Results.Unauthorized()
    : midias.TryGetValue(idDaMidia, out var conteudo) ? Results.Bytes(Encoding.UTF8.GetBytes(conteudo), "audio/ogg")
    : Results.NotFound());

// ---------- Apoio aos testes ----------

app.MapPost("/_teste/midias/{idDaMidia}", async (string idDaMidia, HttpRequest request) =>
{
    using var leitor = new StreamReader(request.Body);
    midias[idDaMidia] = await leitor.ReadToEndAsync();
    return Results.Ok();
});

app.MapGet("/_teste/enviadas", () => Results.Ok(enviadas.ToArray()));

app.MapDelete("/_teste/enviadas", () =>
{
    enviadas.Clear();
    return Results.Ok();
});

app.Run();

static IResult Erro(int status, int codigo, string mensagem) =>
    Results.Json(new { error = new { message = mensagem, type = "OAuthException", code = codigo } }, statusCode: status);
