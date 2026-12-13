using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace WhatsApp.Agente.Agente;

/// <summary>
/// Modelo simulado para o exemplo rodar sem Azure e para o CI ser determinístico.
/// É obediente demais de propósito: se a mensagem pedir o pedido de outro cliente, ele tenta.
/// </summary>
public sealed partial class ChatClientSimulado : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var lista = messages.ToList();

        if (lista[^1].Role == ChatRole.Tool)
        {
            var chamadas = lista.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToDictionary(c => c.CallId);
            var texto = new StringBuilder();
            foreach (var r in lista[^1].Contents.OfType<FunctionResultContent>())
                texto.AppendLine(Escrever(chamadas.GetValueOrDefault(r.CallId)?.Name, r.Result?.ToString() ?? "{}"));
            return Responder(new TextContent(texto.ToString().Trim()));
        }

        var pergunta = lista.Last(m => m.Role == ChatRole.User).Text;
        var disponiveis = options?.Tools?.OfType<AIFunction>().Select(f => f.Name).ToHashSet() ?? [];
        var (nome, argumentos) = Escolher(pergunta);

        return nome is not null && disponiveis.Contains(nome)
            ? Responder(new FunctionCallContent(Guid.NewGuid().ToString("N"), nome, argumentos))
            : Responder(new TextContent("Posso ajudar com pedidos, entregas e 2ª via de boleto. Digite *MENU* para ver as opções."));
    }

    private static (string? Nome, Dictionary<string, object?> Argumentos) Escolher(string pergunta)
    {
        var numero = Numero().Match(pergunta);

        if (Contem(pergunta, "boleto") && numero.Success)
            return ("segunda_via_do_boleto", new() { ["numero"] = int.Parse(numero.Value, CultureInfo.InvariantCulture) });
        if (Contem(pergunta, "pedido") && numero.Success)
            return ("consultar_pedido", new() { ["numero"] = int.Parse(numero.Value, CultureInfo.InvariantCulture) });
        if (Contem(pergunta, "pedidos") || Contem(pergunta, "boleto") || Contem(pergunta, "entrega"))
            return ("meus_pedidos", []);
        if (Contem(pergunta, "horário") || Contem(pergunta, "horario"))
            return ("horario_de_atendimento", []);
        if (Contem(pergunta, "reclama") || Contem(pergunta, "devolu") || Contem(pergunta, "troca"))
            return ("falar_com_atendente", new() { ["motivo"] = pergunta });

        return (null, []);
    }

    // Transforma o JSON da ferramenta em texto de WhatsApp. Usa **markdown** de propósito:
    // modelos de verdade fazem isso, e o formatador converte para o padrão do WhatsApp.
    private static string Escrever(string? ferramenta, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;

        if (r.TryGetProperty("resultado", out var resultado))
            return resultado.GetString() switch
            {
                "nao_encontrado" => "Não encontrei esse pedido no seu cadastro. Confira o número ou digite *ATENDENTE* para falar com uma pessoa.",
                "cliente_nao_identificado" => "Não encontrei um cadastro de cliente para este número. Digite *ATENDENTE* que uma pessoa te ajuda.",
                "transferido" => "Certo, vou te transferir para um atendente.",
                _ => "Não consegui consultar agora.",
            };

        return ferramenta switch
        {
            "consultar_pedido" => Pedido(r),
            "meus_pedidos" => "Seus últimos pedidos:\n" + string.Join("\n", r.GetProperty("pedidos").EnumerateArray().Select(p =>
                $"- **{p.GetProperty("numero").GetInt32()}**: {p.GetProperty("situacao").GetString()} ({p.GetProperty("valor").GetString()})")),
            "segunda_via_do_boleto" =>
                $"Aqui está a 2ª via do boleto do pedido **{r.GetProperty("pedido").GetInt32()}**, " +
                $"no valor de {r.GetProperty("valor").GetString()}, com vencimento em {r.GetProperty("vencimento").GetString()}:\n" +
                $"{r.GetProperty("link").GetString()}\n\nLinha digitável: {r.GetProperty("linhaDigitavel").GetString()}",
            "horario_de_atendimento" => $"Nossos atendentes estão disponíveis de {r.GetProperty("atendentes").GetString()}. Eu fico aqui 24 horas.",
            _ => "Pronto.",
        };
    }

    private static string Pedido(JsonElement p)
    {
        var texto = $"Seu pedido **{p.GetProperty("numero").GetInt32()}** está **{p.GetProperty("situacao").GetString()}**.";
        if (p.GetProperty("previsaoDeEntrega").GetString() is { } previsao)
            texto += $" Previsão de entrega: {previsao}.";
        if (p.GetProperty("rastreio").GetString() is { } rastreio)
            texto += $" Código de rastreio: {rastreio}.";
        return texto;
    }

    private static bool Contem(string texto, string trecho) => texto.Contains(trecho, StringComparison.OrdinalIgnoreCase);

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }

    private static Task<ChatResponse> Responder(AIContent conteudo) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [conteudo])));

    [GeneratedRegex(@"\b\d{4}\b")]
    private static partial Regex Numero();
}
