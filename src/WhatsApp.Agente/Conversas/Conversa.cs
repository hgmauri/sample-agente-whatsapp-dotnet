using Microsoft.Extensions.AI;
using WhatsApp.Agente.WhatsApp;

namespace WhatsApp.Agente.Conversas;

public enum Modo { Agente, AtendimentoHumano }

/// <summary>Estado de uma conversa no WhatsApp. A chave é o BSUID quando existir, senão o telefone.</summary>
public sealed class Conversa(string chave)
{
    /// <summary>Quantas mensagens do histórico vão para o modelo. Mais contexto = mais tokens = mais custo.</summary>
    public const int MensagensNoHistorico = 12;

    public string Chave { get; } = chave;
    public Destinatario Destinatario { get; set; } = new(null, null);
    public string? Nome { get; set; }
    public int? CodigoCliente { get; set; }

    /// <summary>Última mensagem DO USUÁRIO. Abre a janela de atendimento de 24 horas.</summary>
    public DateTimeOffset? UltimaMensagemDoUsuario { get; set; }

    public Modo Modo { get; set; } = Modo.Agente;
    public bool OptOut { get; set; }
    public bool JaSeApresentou { get; set; }

    public List<ChatMessage> Historico { get; } = [];
    public Queue<DateTimeOffset> MensagensRecentes { get; } = new();

    // Uma conversa processa uma mensagem por vez, na ordem em que chegaram
    public SemaphoreSlim Trava { get; } = new(1, 1);

    public bool JanelaAberta(DateTimeOffset agora) =>
        UltimaMensagemDoUsuario is { } ultima && agora - ultima < TimeSpan.FromHours(24);

    public void Registrar(ChatMessage mensagem)
    {
        Historico.Add(mensagem);
        if (Historico.Count > MensagensNoHistorico)
            Historico.RemoveRange(0, Historico.Count - MensagensNoHistorico);
    }
}
