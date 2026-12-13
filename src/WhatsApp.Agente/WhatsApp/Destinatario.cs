namespace WhatsApp.Agente.WhatsApp;

/// <summary>
/// Quem recebe a mensagem. Com os nomes de usuário do WhatsApp, o telefone pode não vir no webhook:
/// a identidade estável passa a ser o BSUID (business-scoped user ID), e o telefone vira um atributo opcional.
/// </summary>
public sealed record Destinatario(string? Telefone, string? UserId)
{
    /// <summary>Chave do contato no seu sistema: o BSUID quando existir, senão o telefone.</summary>
    public string Chave => UserId ?? Telefone ?? throw new InvalidOperationException("Contato sem telefone e sem BSUID.");

    /// <summary>Telefone mascarado para log (LGPD): +55 27 9****-0001.</summary>
    public string ParaLog => Telefone is { Length: > 8 } t ? $"{t[..4]}****{t[^4..]}" : UserId is { Length: > 6 } u ? $"{u[..5]}…" : "?";
}
