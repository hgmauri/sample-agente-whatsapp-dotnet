namespace WhatsApp.Agente.WhatsApp;

/// <summary>
/// Configuração da WhatsApp Cloud API. Em produção, AccessToken, AppSecret e VerifyToken
/// ficam no Key Vault, nunca no appsettings.json. O token deve ser de um System User, não o temporário de 24 horas.
/// </summary>
public sealed class OpcoesWhatsApp
{
    public const string Secao = "WhatsApp";

    /// <summary>https://graph.facebook.com/ em produção. No exemplo, aponta para o simulador da Meta.</summary>
    public required Uri GraphUrl { get; init; }

    /// <summary>Versão da Graph API. Fixe a versão e atualize de forma planejada: cada uma tem data de expiração.</summary>
    public required string VersaoDaApi { get; init; }

    /// <summary>Id do número comercial (não é o telefone): WhatsApp Manager, API Setup.</summary>
    public required string PhoneNumberId { get; init; }

    public required string AccessToken { get; init; }

    /// <summary>Chave do app na Meta, usada para validar a assinatura X-Hub-Signature-256 de cada webhook.</summary>
    public required string AppSecret { get; init; }

    /// <summary>Texto que você escolhe e informa na Meta ao cadastrar a URL do webhook.</summary>
    public required string VerifyToken { get; init; }
}
