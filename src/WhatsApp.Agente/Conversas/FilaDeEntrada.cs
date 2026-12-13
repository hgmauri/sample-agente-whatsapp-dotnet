using System.Threading.Channels;
using WhatsApp.Agente.WhatsApp;

namespace WhatsApp.Agente.Conversas;

public sealed record MensagemRecebida(MensagemDoWebhook Mensagem, ContatoDoWebhook? Contato);

/// <summary>
/// O webhook só valida, enfileira e responde 200. Quem fala com o modelo é o processador em segundo plano.
/// Chamar o LLM dentro do webhook faz a Meta estourar o tempo e reenviar a mensagem.
/// Em produção: Azure Service Bus com sessões por contato (ordem garantida e várias instâncias).
/// </summary>
public sealed class FilaDeEntrada
{
    private readonly Channel<MensagemRecebida> _canal = Channel.CreateBounded<MensagemRecebida>(
        new BoundedChannelOptions(1_000) { FullMode = BoundedChannelFullMode.Wait });

    public ValueTask EnfileirarAsync(MensagemRecebida mensagem, CancellationToken ct) => _canal.Writer.WriteAsync(mensagem, ct);

    public IAsyncEnumerable<MensagemRecebida> LerTodasAsync(CancellationToken ct) => _canal.Reader.ReadAllAsync(ct);
}
