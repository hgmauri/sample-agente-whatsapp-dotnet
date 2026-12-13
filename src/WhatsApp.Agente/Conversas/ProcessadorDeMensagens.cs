using Microsoft.Extensions.AI;
using WhatsApp.Agente.Agente;
using WhatsApp.Agente.Negocio;
using WhatsApp.Agente.WhatsApp;

namespace WhatsApp.Agente.Conversas;

/// <summary>
/// Consome a fila: uma conversa por vez por contato (ordem garantida), várias conversas em paralelo.
/// </summary>
public sealed partial class ProcessadorDeMensagens(
    FilaDeEntrada fila,
    RepositorioDeConversas conversas,
    Idempotencia idempotencia,
    Loja loja,
    ClienteWhatsApp whatsApp,
    IChatClient modelo,
    ITranscritor transcritor,
    IAtendimentoHumano atendimento,
    TimeProvider relogio,
    ILogger<ProcessadorDeMensagens> logger) : BackgroundService
{
    // Proteção de custo e abuso: mais que isso em 10 minutos, o agente para de responder por um tempo
    private const int LimiteDeMensagens = 15;
    private static readonly TimeSpan JanelaDoLimite = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _paralelismo = new(8);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var recebida in fila.LerTodasAsync(stoppingToken))
        {
            await _paralelismo.WaitAsync(stoppingToken);
            _ = Task.Run(async () =>
            {
                try { await ProcessarAsync(recebida, stoppingToken); }
                catch (Exception ex) when (ex is not OperationCanceledException) { LogFalha(logger, ex, recebida.Mensagem.Type); }
                finally { _paralelismo.Release(); }
            }, stoppingToken);
        }
    }

    public async Task ProcessarAsync(MensagemRecebida recebida, CancellationToken ct)
    {
        var (mensagem, contato) = recebida;

        if (!idempotencia.PrimeiraVez(mensagem.Id))
        {
            LogDuplicada(logger);
            return;
        }

        if (mensagem.Type == "system")
        {
            TratarAvisoDoSistema(mensagem.System);
            return;
        }

        var destinatario = new Destinatario(mensagem.From ?? contato?.WaId, mensagem.FromUserId ?? contato?.UserId);
        var conversa = conversas.Obter(destinatario.Chave);

        await conversa.Trava.WaitAsync(ct);
        try
        {
            await ProcessarNaConversaAsync(conversa, destinatario, mensagem, contato, ct);
        }
        finally
        {
            conversa.Trava.Release();
        }
    }

    private async Task ProcessarNaConversaAsync(Conversa conversa, Destinatario destinatario, MensagemDoWebhook mensagem, ContatoDoWebhook? contato, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();

        // Mantém telefone e BSUID atualizados: o telefone pode deixar de vir no webhook
        conversa.Destinatario = new Destinatario(destinatario.Telefone ?? conversa.Destinatario.Telefone, destinatario.UserId ?? conversa.Destinatario.UserId);
        conversa.Nome = contato?.Profile?.Name ?? conversa.Nome;
        conversa.UltimaMensagemDoUsuario = agora; // abre (ou renova) a janela de 24 horas

        var cliente = loja.Identificar(destinatario.Telefone, destinatario.UserId);
        conversa.CodigoCliente = cliente?.Codigo ?? conversa.CodigoCliente;
        cliente ??= conversa.CodigoCliente is int codigo ? loja.ClientePorCodigo(codigo) : null;

        var texto = await ExtrairTextoAsync(mensagem, ct);
        LogRecebida(logger, conversa.Destinatario.ParaLog, mensagem.Type);

        // ---- Comandos que não passam pelo modelo ----
        var comando = texto is null ? "" : FormatoWhatsApp.Comando(texto);

        if (comando is "SAIR" or "PARAR" or "STOP")
        {
            conversa.OptOut = true;
            await EnviarAsync(conversa, "Pronto, você não vai mais receber avisos da Distribuidora Boa Vista por aqui. Se mudar de ideia, envie *VOLTAR*.", ct);
            return;
        }

        if (comando == "VOLTAR")
        {
            conversa.OptOut = false;
            await EnviarAsync(conversa, "Que bom ter você de volta! Você voltará a receber os avisos dos seus pedidos.", ct);
            return;
        }

        // Em atendimento humano, o agente fica em silêncio: quem responde é a pessoa
        if (conversa.Modo == Modo.AtendimentoHumano)
        {
            LogEncaminhada(logger);
            return;
        }

        if (!DentroDoLimite(conversa, agora))
            return;

        if (texto is null)
        {
            await EnviarAsync(conversa, "Por aqui eu entendo texto, áudio e as opções do menu. Pode me contar por escrito o que precisa?", ct);
            return;
        }

        if (comando is "ATENDENTE" or "HUMANO" or "PESSOA")
        {
            await TransferirAsync(conversa, "Cliente pediu atendimento humano", ct);
            return;
        }

        // A partir daqui o cliente espera uma resposta: marca como lida e mostra "digitando..."
        await whatsApp.MarcarComoLidaEDigitandoAsync(mensagem.Id, ct);

        if (!conversa.JaSeApresentou)
        {
            conversa.JaSeApresentou = true;
            await EnviarAsync(conversa, PromptDoAgente.Apresentacao(conversa.Nome), ct);
        }

        if (comando == "MENU")
        {
            await EnviarMenuAsync(conversa, ct);
            return;
        }

        await ResponderComOAgenteAsync(conversa, cliente, texto, ct);
    }

    private async Task ResponderComOAgenteAsync(Conversa conversa, Cliente? cliente, string texto, CancellationToken ct)
    {
        var ferramentas = new FerramentasDoAgente(loja, cliente);

        List<ChatMessage> mensagens = [new(ChatRole.System, PromptDoAgente.Sistema), .. conversa.Historico, new(ChatRole.User, texto)];

        var resposta = await modelo.GetResponseAsync(mensagens, new ChatOptions
        {
            Tools = ferramentas.Todas(),
            MaxOutputTokens = 600,
        }, ct);

        // Histórico só com o texto: resultado de ferramenta não volta para a próxima chamada (economia de token e de dado)
        conversa.Registrar(new ChatMessage(ChatRole.User, texto));

        if (ferramentas.MotivoDoAtendimentoHumano is { } motivo)
        {
            await TransferirAsync(conversa, motivo, ct);
            return;
        }

        if (!string.IsNullOrWhiteSpace(resposta.Text))
        {
            conversa.Registrar(new ChatMessage(ChatRole.Assistant, resposta.Text));
            await EnviarAsync(conversa, resposta.Text, ct);
        }

        // Atalhos com botões depois de falar de um pedido: o cliente toca em vez de digitar
        var chamada = resposta.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>()
            .FirstOrDefault(c => c.Name == "consultar_pedido");

        if (chamada?.Arguments is { } argumentos && argumentos.TryGetValue("numero", out var valor)
            && int.TryParse(valor?.ToString(), out var numero) && cliente is not null && loja.BoletoDo(cliente, numero) is not null)
            await whatsApp.EnviarBotoesAsync(conversa.Destinatario, "Posso ajudar com mais alguma coisa?",
                [($"boleto:{numero}", "2ª via do boleto"), ("meus_pedidos", "Meus pedidos"), ("atendente", "Falar com atendente")], ct);
    }

    /// <summary>Texto, clique em botão, opção de lista ou áudio viram texto. O resto, null.</summary>
    private async Task<string?> ExtrairTextoAsync(MensagemDoWebhook mensagem, CancellationToken ct)
    {
        switch (mensagem.Type)
        {
            case "text":
                return mensagem.Text?.Body;

            case "interactive":
                var opcao = mensagem.Interactive?.ButtonReply ?? mensagem.Interactive?.ListReply;
                return opcao?.Id switch
                {
                    null => null,
                    "atendente" => "ATENDENTE",
                    "meus_pedidos" => "Quais são os meus pedidos?",
                    "horario" => "Qual o horário de atendimento?",
                    var id when id.StartsWith("boleto:", StringComparison.Ordinal) => $"Quero a 2ª via do boleto do pedido {id["boleto:".Length..]}",
                    _ => opcao.Title,
                };

            case "button":
                return mensagem.Button?.Payload ?? mensagem.Button?.Text;

            case "audio" when mensagem.Audio is not null:
                var (conteudo, mime) = await whatsApp.BaixarMidiaAsync(mensagem.Audio.Id, ct);
                return await transcritor.TranscreverAsync(conteudo, mime, ct);

            case "image" or "document" when (mensagem.Image ?? mensagem.Document)?.Caption is { Length: > 0 } legenda:
                return legenda;

            default:
                return null;
        }
    }

    private async Task EnviarMenuAsync(Conversa conversa, CancellationToken ct) =>
        await whatsApp.EnviarListaAsync(conversa.Destinatario, "Como posso ajudar?", "Ver opções",
        [
            ("meus_pedidos", "Meus pedidos", "Situação e previsão de entrega"),
            ("horario", "Horário de atendimento", "Quando há atendentes disponíveis"),
            ("atendente", "Falar com atendente", "Transferir para uma pessoa"),
        ], ct);

    private async Task TransferirAsync(Conversa conversa, string motivo, CancellationToken ct)
    {
        conversa.Modo = Modo.AtendimentoHumano;
        await atendimento.SolicitarAsync(new PedidoDeAtendimento(conversa.Chave, conversa.Nome, motivo, relogio.GetUtcNow()), ct);
        await EnviarAsync(conversa, "Vou te transferir para um atendente. Nosso horário é de segunda a sexta, das 8h às 18h. " +
            "Pode deixar sua mensagem aqui que respondemos por este mesmo número.", ct);
    }

    private async Task EnviarAsync(Conversa conversa, string texto, CancellationToken ct)
    {
        // Mensagem livre só com a janela de 24 horas aberta. Fora dela, só template.
        if (!conversa.JanelaAberta(relogio.GetUtcNow()))
        {
            LogJanelaFechada(logger);
            return;
        }

        foreach (var parte in FormatoWhatsApp.Dividir(FormatoWhatsApp.Converter(texto), ClienteWhatsApp.LimiteDeTexto))
            await whatsApp.EnviarTextoAsync(conversa.Destinatario, parte, ct);
    }

    private bool DentroDoLimite(Conversa conversa, DateTimeOffset agora)
    {
        while (conversa.MensagensRecentes.TryPeek(out var antiga) && agora - antiga > JanelaDoLimite)
            conversa.MensagensRecentes.Dequeue();

        conversa.MensagensRecentes.Enqueue(agora);
        if (conversa.MensagensRecentes.Count <= LimiteDeMensagens)
            return true;

        LogLimite(logger, conversa.Destinatario.ParaLog);
        return false;
    }

    private void TratarAvisoDoSistema(SistemaRecebido? aviso)
    {
        // O usuário trocou de número ou de BSUID: o histórico e o vínculo com o cliente acompanham
        if (aviso?.Type == "user_changed_user_id" && aviso.PreviousUserId is { } anterior && aviso.UserId is { } novo)
        {
            conversas.TrocarChave(anterior, novo);
            loja.AtualizarBsuid(anterior, novo);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Mensagem de {Contato} ({Tipo})")]
    private static partial void LogRecebida(ILogger logger, string contato, string tipo);

    [LoggerMessage(Level = LogLevel.Information, Message = "Mensagem duplicada ignorada (reenvio da Meta)")]
    private static partial void LogDuplicada(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Conversa em atendimento humano: mensagem encaminhada, agente em silêncio")]
    private static partial void LogEncaminhada(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Janela de 24 horas fechada: mensagem livre não enviada")]
    private static partial void LogJanelaFechada(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Limite de mensagens atingido por {Contato}")]
    private static partial void LogLimite(ILogger logger, string contato);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao processar mensagem do tipo {Tipo}")]
    private static partial void LogFalha(ILogger logger, Exception ex, string tipo);
}
