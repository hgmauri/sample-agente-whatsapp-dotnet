using System.Collections.Concurrent;

namespace WhatsApp.Agente.Conversas;

public sealed record PedidoDeAtendimento(string Chave, string? Nome, string Motivo, DateTimeOffset Quando);

/// <summary>
/// Onde a conversa vai parar quando sai do agente. No exemplo, uma fila em memória exposta na API de administração.
/// Em produção: Chatwoot, Zendesk, Blip, Dynamics 365 Contact Center, Teams ou o CRM da empresa.
/// A política do WhatsApp para agentes de IA exige um caminho para atendimento humano.
/// </summary>
public interface IAtendimentoHumano
{
    Task SolicitarAsync(PedidoDeAtendimento pedido, CancellationToken ct);
    IReadOnlyList<PedidoDeAtendimento> Pendentes();
    void Concluir(string chave);
}

public sealed partial class FilaDeAtendimentoHumano(ILogger<FilaDeAtendimentoHumano> logger) : IAtendimentoHumano
{
    private readonly ConcurrentDictionary<string, PedidoDeAtendimento> _fila = new(StringComparer.Ordinal);

    public Task SolicitarAsync(PedidoDeAtendimento pedido, CancellationToken ct)
    {
        _fila[pedido.Chave] = pedido;
        LogSolicitado(logger, pedido.Motivo);
        return Task.CompletedTask;
    }

    public IReadOnlyList<PedidoDeAtendimento> Pendentes() => [.. _fila.Values.OrderBy(p => p.Quando)];

    public void Concluir(string chave) => _fila.TryRemove(chave, out _);

    [LoggerMessage(Level = LogLevel.Information, Message = "Atendimento humano solicitado: {Motivo}")]
    private static partial void LogSolicitado(ILogger logger, string motivo);
}
