using System.Collections.Concurrent;
using System.Globalization;

namespace WhatsApp.Agente.Negocio;

public sealed record Cliente(int Codigo, string Nome, string? Telefone);

public sealed record Pedido(int Numero, int CodigoCliente, DateOnly Emissao, string Situacao, DateOnly? PrevisaoDeEntrega, decimal Valor, string? CodigoDeRastreio);

public sealed record Boleto(int Pedido, DateOnly Vencimento, decimal Valor, string LinhaDigitavel, string Link);

/// <summary>
/// Os dados da empresa (ERP, CRM). Em produção, isto é a sua API de dados, com escopo por cliente.
/// O agente nunca recebe "consulte o cliente X": ele recebe o cliente que está falando, identificado pelo webhook.
/// </summary>
public sealed class Loja
{
    private readonly List<Cliente> _clientes =
    [
        new(1, "Ana Souza", "5527999990001"),
        new(2, "Bruno Lima", "5527999990002"),
        new(3, "Carla Dias", "5527999990003"),
    ];

    private readonly List<Pedido> _pedidos;
    private readonly List<Boleto> _boletos;

    // Vínculo BSUID -> cliente. Preenchido quando o contato chega com telefone e BSUID juntos.
    private readonly ConcurrentDictionary<string, int> _bsuids = new(StringComparer.Ordinal);

    public Loja(TimeProvider relogio)
    {
        var hoje = DateOnly.FromDateTime(relogio.GetLocalNow().Date);
        _pedidos =
        [
            new(7001, 1, hoje.AddDays(-3), "em rota de entrega", hoje.AddDays(1), 1_249.90m, "BR123456789ES"),
            new(7002, 1, hoje.AddDays(-20), "entregue", hoje.AddDays(-14), 389.00m, "BR987654321ES"),
            new(7003, 2, hoje.AddDays(-1), "em separação", hoje.AddDays(4), 15_870.00m, null),
            new(7004, 3, hoje.AddDays(-2), "faturado", hoje.AddDays(2), 2_100.00m, null),
        ];
        _boletos =
        [
            new(7001, hoje.AddDays(5), 1_249.90m, "34191.79001 01043.510047 91020.150008 1 10010000124990", "https://boletos.exemplo.com.br/7001"),
            new(7003, hoje.AddDays(10), 15_870.00m, "34191.79001 01043.510047 91020.150008 2 10020001587000", "https://boletos.exemplo.com.br/7003"),
            new(7004, hoje.AddDays(8), 2_100.00m, "34191.79001 01043.510047 91020.150008 3 10030000210000", "https://boletos.exemplo.com.br/7004"),
        ];
    }

    /// <summary>Identifica o cliente pelo telefone ou pelo BSUID. Telefone novo com BSUID cria o vínculo.</summary>
    public Cliente? Identificar(string? telefone, string? userId)
    {
        if (telefone is not null && _clientes.FirstOrDefault(c => c.Telefone == telefone) is { } porTelefone)
        {
            if (userId is not null)
                _bsuids[userId] = porTelefone.Codigo;
            return porTelefone;
        }

        return userId is not null && _bsuids.TryGetValue(userId, out var codigo)
            ? _clientes.First(c => c.Codigo == codigo)
            : null;
    }

    /// <summary>Quando a Meta avisa que o BSUID mudou, o vínculo acompanha.</summary>
    public void AtualizarBsuid(string anterior, string novo)
    {
        if (_bsuids.TryRemove(anterior, out var codigo))
            _bsuids[novo] = codigo;
    }

    public IReadOnlyList<Pedido> PedidosDo(Cliente cliente) =>
        [.. _pedidos.Where(p => p.CodigoCliente == cliente.Codigo).OrderByDescending(p => p.Emissao)];

    // Pedido de outro cliente e pedido inexistente: a mesma resposta
    public Pedido? PedidoDo(Cliente cliente, int numero) =>
        _pedidos.FirstOrDefault(p => p.Numero == numero && p.CodigoCliente == cliente.Codigo);

    public Boleto? BoletoDo(Cliente cliente, int numeroDoPedido) =>
        PedidoDo(cliente, numeroDoPedido) is null ? null : _boletos.FirstOrDefault(b => b.Pedido == numeroDoPedido);

    public Cliente? ClientePorCodigo(int codigo) => _clientes.FirstOrDefault(c => c.Codigo == codigo);

    public static string Dinheiro(decimal valor) => valor.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
}
