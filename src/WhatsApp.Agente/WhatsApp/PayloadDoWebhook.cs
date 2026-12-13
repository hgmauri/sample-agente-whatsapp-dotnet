using System.Text.Json.Serialization;

namespace WhatsApp.Agente.WhatsApp;

// Modelo do webhook da WhatsApp Cloud API (campo "messages"), só com o que o agente usa.
// Desde 2026, contatos com nome de usuário podem chegar SEM telefone: "from" e "wa_id" ficam vazios
// e a identidade vem no BSUID ("from_user_id" / "user_id").

public sealed record PayloadDoWebhook([property: JsonPropertyName("object")] string? Objeto, List<Entrada>? Entry);

public sealed record Entrada(string? Id, List<Mudanca>? Changes);

public sealed record Mudanca(string? Field, ValorDaMudanca? Value);

public sealed record ValorDaMudanca(
    [property: JsonPropertyName("messaging_product")] string? MessagingProduct,
    Metadados? Metadata,
    List<ContatoDoWebhook>? Contacts,
    List<MensagemDoWebhook>? Messages,
    List<StatusDoWebhook>? Statuses);

public sealed record Metadados(
    [property: JsonPropertyName("display_phone_number")] string? DisplayPhoneNumber,
    [property: JsonPropertyName("phone_number_id")] string? PhoneNumberId);

public sealed record ContatoDoWebhook(
    PerfilDoContato? Profile,
    [property: JsonPropertyName("wa_id")] string? WaId,
    [property: JsonPropertyName("user_id")] string? UserId);

public sealed record PerfilDoContato(string? Name);

public sealed record MensagemDoWebhook(
    string Id,
    string? From,
    [property: JsonPropertyName("from_user_id")] string? FromUserId,
    string? Timestamp,
    string Type,
    TextoRecebido? Text,
    InterativoRecebido? Interactive,
    BotaoRecebido? Button,
    MidiaRecebida? Audio,
    MidiaRecebida? Image,
    MidiaRecebida? Document,
    LocalizacaoRecebida? Location,
    SistemaRecebido? System);

public sealed record TextoRecebido(string? Body);

public sealed record InterativoRecebido(
    string? Type,
    [property: JsonPropertyName("button_reply")] RespostaDeOpcao? ButtonReply,
    [property: JsonPropertyName("list_reply")] RespostaDeOpcao? ListReply);

public sealed record RespostaDeOpcao(string Id, string? Title);

/// <summary>Clique em botão de resposta rápida de um template.</summary>
public sealed record BotaoRecebido(string? Payload, string? Text);

public sealed record MidiaRecebida(string Id, [property: JsonPropertyName("mime_type")] string? MimeType, string? Caption);

public sealed record LocalizacaoRecebida(double Latitude, double Longitude, string? Name);

/// <summary>Avisos do sistema, como troca de número ("user_changed_number") ou de BSUID ("user_changed_user_id").</summary>
public sealed record SistemaRecebido(
    string? Type,
    string? Body,
    [property: JsonPropertyName("wa_id")] string? WaId,
    [property: JsonPropertyName("user_id")] string? UserId,
    [property: JsonPropertyName("previous_user_id")] string? PreviousUserId);

public sealed record StatusDoWebhook(
    string Id,
    string Status,
    string? Timestamp,
    [property: JsonPropertyName("recipient_id")] string? RecipientId,
    [property: JsonPropertyName("recipient_user_id")] string? RecipientUserId,
    PrecoDoStatus? Pricing,
    List<ErroDoStatus>? Errors);

public sealed record PrecoDoStatus(bool? Billable, string? Category, string? Type);

public sealed record ErroDoStatus(int Code, string? Title, string? Message);
