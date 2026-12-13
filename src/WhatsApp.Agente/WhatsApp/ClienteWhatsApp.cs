using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace WhatsApp.Agente.WhatsApp;

/// <summary>
/// Cliente da WhatsApp Cloud API (Graph API). Só HttpClient: não precisa de SDK.
/// </summary>
public sealed partial class ClienteWhatsApp(HttpClient http, IOptions<OpcoesWhatsApp> opcoes, ILogger<ClienteWhatsApp> logger)
{
    /// <summary>Limite de caracteres do corpo de uma mensagem de texto no WhatsApp.</summary>
    public const int LimiteDeTexto = 4096;

    private readonly OpcoesWhatsApp _opcoes = opcoes.Value;

    private string UrlDeMensagens => $"{_opcoes.VersaoDaApi}/{_opcoes.PhoneNumberId}/messages";

    /// <summary>Marca como lida (os dois tiques azuis) e mostra "digitando..." por até 25 segundos.</summary>
    public Task MarcarComoLidaEDigitandoAsync(string idDaMensagem, CancellationToken ct) =>
        PostarAsync(new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["status"] = "read",
            ["message_id"] = idDaMensagem,
            ["typing_indicator"] = new JsonObject { ["type"] = "text" },
        }, ct);

    public Task<string?> EnviarTextoAsync(Destinatario para, string texto, CancellationToken ct) =>
        EnviarAsync(para, "text", new JsonObject { ["preview_url"] = true, ["body"] = texto }, ct);

    /// <summary>Até 3 botões de resposta rápida, título com até 20 caracteres.</summary>
    public Task<string?> EnviarBotoesAsync(Destinatario para, string texto, IReadOnlyList<(string Id, string Titulo)> botoes, CancellationToken ct)
    {
        if (botoes.Count is 0 or > 3)
            throw new ArgumentException("O WhatsApp aceita de 1 a 3 botões.", nameof(botoes));

        var lista = new JsonArray();
        foreach (var (id, titulo) in botoes)
            lista.Add(new JsonObject { ["type"] = "reply", ["reply"] = new JsonObject { ["id"] = id, ["title"] = Cortar(titulo, 20) } });

        return EnviarAsync(para, "interactive", new JsonObject
        {
            ["type"] = "button",
            ["body"] = new JsonObject { ["text"] = texto },
            ["action"] = new JsonObject { ["buttons"] = lista },
        }, ct);
    }

    /// <summary>Lista com até 10 opções no total. Título da opção com até 24 caracteres.</summary>
    public Task<string?> EnviarListaAsync(Destinatario para, string texto, string textoDoBotao,
        IReadOnlyList<(string Id, string Titulo, string Descricao)> opcoes, CancellationToken ct)
    {
        var linhas = new JsonArray();
        foreach (var (id, titulo, descricao) in opcoes.Take(10))
            linhas.Add(new JsonObject { ["id"] = id, ["title"] = Cortar(titulo, 24), ["description"] = Cortar(descricao, 72) });

        return EnviarAsync(para, "interactive", new JsonObject
        {
            ["type"] = "list",
            ["body"] = new JsonObject { ["text"] = texto },
            ["action"] = new JsonObject
            {
                ["button"] = Cortar(textoDoBotao, 20),
                ["sections"] = new JsonArray { new JsonObject { ["title"] = "Opções", ["rows"] = linhas } },
            },
        }, ct);
    }

    /// <summary>
    /// Template aprovado pela Meta. É a ÚNICA forma de iniciar conversa ou de falar com quem não escreveu
    /// nas últimas 24 horas.
    /// </summary>
    public Task<string?> EnviarTemplateAsync(Destinatario para, string nome, string idioma, IReadOnlyList<string> parametros, CancellationToken ct)
    {
        var valores = new JsonArray();
        foreach (var p in parametros)
            valores.Add(new JsonObject { ["type"] = "text", ["text"] = p });

        return EnviarAsync(para, "template", new JsonObject
        {
            ["name"] = nome,
            ["language"] = new JsonObject { ["code"] = idioma },
            ["components"] = new JsonArray { new JsonObject { ["type"] = "body", ["parameters"] = valores } },
        }, ct);
    }

    /// <summary>Baixa uma mídia recebida (áudio, imagem, documento): primeiro a URL, depois o arquivo, os dois com o token.</summary>
    public async Task<(byte[] Conteudo, string? MimeType)> BaixarMidiaAsync(string idDaMidia, CancellationToken ct)
    {
        var info = await http.GetFromJsonAsync<JsonElement>($"{_opcoes.VersaoDaApi}/{Uri.EscapeDataString(idDaMidia)}", ct);
        var url = info.GetProperty("url").GetString() ?? throw new InvalidOperationException("Mídia sem URL.");
        var mime = info.TryGetProperty("mime_type", out var m) ? m.GetString() : null;

        // A URL da mídia expira em poucos minutos e também exige o token
        using var resposta = await http.GetAsync(new Uri(url), ct);
        resposta.EnsureSuccessStatusCode();
        return (await resposta.Content.ReadAsByteArrayAsync(ct), mime);
    }

    private async Task<string?> EnviarAsync(Destinatario para, string tipo, JsonObject conteudo, CancellationToken ct)
    {
        var corpo = new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["type"] = tipo,
            [tipo] = conteudo,
        };

        // Telefone tem precedência quando os dois existem. Sem telefone, envia para o BSUID no campo "recipient".
        if (para.Telefone is not null)
            corpo["to"] = para.Telefone;
        else
            corpo["recipient"] = para.UserId;

        var resposta = await PostarAsync(corpo, ct);
        return resposta?["messages"]?[0]?["id"]?.GetValue<string>();
    }

    private async Task<JsonNode?> PostarAsync(JsonObject corpo, CancellationToken ct)
    {
        using var resposta = await http.PostAsJsonAsync(UrlDeMensagens, corpo, ct);
        var texto = await resposta.Content.ReadAsStringAsync(ct);

        if (!resposta.IsSuccessStatusCode)
        {
            // Erros comuns: 131047 (janela de 24h fechada), 131026 (não entregável), 131062 (BSUID não aceito), 130429 (limite de taxa)
            LogErroDaApi(logger, (int)resposta.StatusCode, texto);
            throw new WhatsAppApiException((int)resposta.StatusCode, texto);
        }

        return JsonNode.Parse(texto);
    }

    private static string Cortar(string texto, int limite) => texto.Length <= limite ? texto : texto[..(limite - 1)] + "…";

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp API respondeu {Status}: {Corpo}")]
    private static partial void LogErroDaApi(ILogger logger, int status, string corpo);
}

public sealed class WhatsAppApiException(int status, string corpo)
    : Exception($"WhatsApp API respondeu {status}: {corpo}")
{
    public int Status { get; } = status;
    public string Corpo { get; } = corpo;
}

/// <summary>Coloca o token em toda chamada à Graph API, inclusive no download de mídia.</summary>
public sealed class TokenDaGraphApi(IOptions<OpcoesWhatsApp> opcoes) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opcoes.Value.AccessToken);
        return base.SendAsync(request, cancellationToken);
    }
}
