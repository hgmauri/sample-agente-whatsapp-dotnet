using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using WhatsApp.Agente.Negocio;

namespace WhatsApp.Agente.Agente;

/// <summary>
/// Ferramentas presas ao cliente que está falando. Nenhuma recebe telefone, código de cliente ou CPF:
/// a identidade vem do webhook assinado pela Meta, nunca do texto da mensagem.
/// </summary>
public sealed class FerramentasDoAgente(Loja loja, Cliente? cliente)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Preenchido quando o modelo pede para transferir a conversa para uma pessoa.</summary>
    public string? MotivoDoAtendimentoHumano { get; private set; }

    public IList<AITool> Todas() =>
    [
        AIFunctionFactory.Create(MeusPedidos, "meus_pedidos", "Lista os últimos pedidos do cliente que está falando."),
        AIFunctionFactory.Create(ConsultarPedido, "consultar_pedido", "Situação, previsão de entrega, valor e rastreio de um pedido do cliente."),
        AIFunctionFactory.Create(SegundaViaDoBoleto, "segunda_via_do_boleto", "Link e linha digitável do boleto de um pedido do cliente."),
        AIFunctionFactory.Create(HorarioDeAtendimento, "horario_de_atendimento", "Horário em que há atendentes disponíveis."),
        AIFunctionFactory.Create(FalarComAtendente, "falar_com_atendente", "Transfere a conversa para um atendente humano."),
    ];

    private string MeusPedidos()
    {
        if (cliente is null)
            return NaoIdentificado();

        var pedidos = loja.PedidosDo(cliente).Take(5).Select(Resumo);
        return JsonSerializer.Serialize(new { pedidos }, Json);
    }

    private string ConsultarPedido([Description("Número do pedido")] int numero)
    {
        if (cliente is null)
            return NaoIdentificado();

        return loja.PedidoDo(cliente, numero) is { } pedido
            ? JsonSerializer.Serialize(Resumo(pedido), Json)
            : """{"resultado":"nao_encontrado"}""";
    }

    private string SegundaViaDoBoleto([Description("Número do pedido")] int numero)
    {
        if (cliente is null)
            return NaoIdentificado();

        return loja.BoletoDo(cliente, numero) is { } boleto
            ? JsonSerializer.Serialize(new
            {
                pedido = boleto.Pedido,
                vencimento = boleto.Vencimento.ToString("dd/MM/yyyy", PtBr),
                valor = Loja.Dinheiro(boleto.Valor),
                linhaDigitavel = boleto.LinhaDigitavel,
                link = boleto.Link,
            }, Json)
            : """{"resultado":"nao_encontrado"}""";
    }

    private static string HorarioDeAtendimento() =>
        """{"atendentes":"segunda a sexta, das 8h às 18h","assistente":"24 horas"}""";

    private string FalarComAtendente([Description("Resumo do motivo, em uma frase")] string motivo)
    {
        MotivoDoAtendimentoHumano = string.IsNullOrWhiteSpace(motivo) ? "Cliente pediu atendimento" : motivo;
        return """{"resultado":"transferido"}""";
    }

    private static object Resumo(Pedido p) => new
    {
        numero = p.Numero,
        emissao = p.Emissao.ToString("dd/MM/yyyy", PtBr),
        situacao = p.Situacao,
        previsaoDeEntrega = p.PrevisaoDeEntrega?.ToString("dd/MM/yyyy", PtBr),
        valor = Loja.Dinheiro(p.Valor),
        rastreio = p.CodigoDeRastreio,
    };

    private static string NaoIdentificado() =>
        """{"resultado":"cliente_nao_identificado","mensagem":"Este número não está no cadastro de clientes."}""";
}
