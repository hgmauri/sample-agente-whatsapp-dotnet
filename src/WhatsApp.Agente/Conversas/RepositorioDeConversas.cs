using System.Collections.Concurrent;

namespace WhatsApp.Agente.Conversas;

/// <summary>
/// Estado em memória para o exemplo. Em produção: Redis, Cosmos DB ou PostgreSQL, porque o app escala
/// em várias instâncias e reinicia. Uma conversa precisa sobreviver a um deploy.
/// </summary>
public sealed class RepositorioDeConversas
{
    private readonly ConcurrentDictionary<string, Conversa> _conversas = new(StringComparer.Ordinal);

    public Conversa Obter(string chave) => _conversas.GetOrAdd(chave, c => new Conversa(c));

    public Conversa? Buscar(string chave) => _conversas.GetValueOrDefault(chave);

    /// <summary>A conversa mais recente do cliente (ele pode ter falado por telefone e por BSUID).</summary>
    public Conversa? BuscarPorCliente(int codigoCliente) =>
        _conversas.Values.Where(c => c.CodigoCliente == codigoCliente)
            .OrderByDescending(c => c.UltimaMensagemDoUsuario ?? DateTimeOffset.MinValue)
            .FirstOrDefault();

    public void TrocarChave(string anterior, string nova)
    {
        if (_conversas.TryRemove(anterior, out var conversa))
            _conversas[nova] = conversa;
    }
}

/// <summary>
/// A Meta reenvia o webhook se não receber 200 rápido, então a mesma mensagem pode chegar mais de uma vez.
/// Guardamos o id de cada mensagem já processada. Em produção: Redis com expiração.
/// </summary>
public sealed class Idempotencia(TimeProvider relogio)
{
    private static readonly TimeSpan Validade = TimeSpan.FromDays(2);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _vistas = new(StringComparer.Ordinal);

    public bool PrimeiraVez(string idDaMensagem)
    {
        var agora = relogio.GetUtcNow();
        if (_vistas.Count > 10_000)
            foreach (var (id, quando) in _vistas)
                if (agora - quando > Validade)
                    _vistas.TryRemove(id, out _);

        return _vistas.TryAdd(idDaMensagem, agora);
    }
}
