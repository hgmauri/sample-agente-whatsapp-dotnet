namespace WhatsApp.Agente.WhatsApp;

/// <summary>
/// Status de entrega das mensagens enviadas (sent, delivered, read, failed). Registrar é o mínimo:
/// é por aqui que você descobre mensagem cobrada, template recusado e número que não recebe.
/// </summary>
public static partial class Status
{
    public static void Registrar(ILogger logger, StatusDoWebhook status)
    {
        if (status.Status == "failed")
        {
            foreach (var erro in status.Errors ?? [])
                LogFalha(logger, status.Id, erro.Code, erro.Title ?? "", Orientacao(erro.Code));
            return;
        }

        LogStatus(logger, status.Id, status.Status, status.Pricing?.Category ?? "-", status.Pricing?.Billable ?? false);
    }

    private static string Orientacao(int codigo) => codigo switch
    {
        131047 => "Janela de 24 horas fechada: só template.",
        131026 => "Mensagem não entregável (número sem WhatsApp ou app desatualizado).",
        131062 => "BSUID não aceito: confira se é do mesmo portfólio.",
        130429 or 131056 => "Limite de taxa: reduza o ritmo e tente de novo depois.",
        131049 => "A Meta não entregou para preservar o engajamento do usuário (marketing).",
        _ => "Consulte os códigos de erro da Cloud API.",
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Status {Id}: {Status} (categoria {Categoria}, cobrada {Cobrada})")]
    private static partial void LogStatus(ILogger logger, string id, string status, string categoria, bool cobrada);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falha na mensagem {Id}: {Codigo} {Titulo}. {Orientacao}")]
    private static partial void LogFalha(ILogger logger, string id, int codigo, string titulo, string orientacao);
}
