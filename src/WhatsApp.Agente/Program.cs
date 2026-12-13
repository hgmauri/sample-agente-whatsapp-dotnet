using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using WhatsApp.Agente;
using WhatsApp.Agente.Agente;
using WhatsApp.Agente.Conversas;
using WhatsApp.Agente.Infra;
using WhatsApp.Agente.Negocio;
using WhatsApp.Agente.WhatsApp;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<OpcoesWhatsApp>().BindConfiguration(OpcoesWhatsApp.Secao).ValidateOnStart();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Loja>();
builder.Services.AddSingleton<RepositorioDeConversas>();
builder.Services.AddSingleton<Idempotencia>();
builder.Services.AddSingleton<FilaDeEntrada>();
builder.Services.AddSingleton<IAtendimentoHumano, FilaDeAtendimentoHumano>();
builder.Services.AddSingleton<ProcessadorDeMensagens>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ProcessadorDeMensagens>());

builder.Services.AddTransient<TokenDaGraphApi>();
builder.Services.AddHttpClient<ClienteWhatsApp>((sp, http) =>
    {
        http.BaseAddress = sp.GetRequiredService<IOptions<OpcoesWhatsApp>>().Value.GraphUrl;
        http.Timeout = TimeSpan.FromSeconds(20);
    })
    .AddHttpMessageHandler<TokenDaGraphApi>();

// Sem Foundry:Endpoint, usa o modelo simulado (é o que o CI usa)
var endpoint = builder.Configuration["Foundry:Endpoint"];
builder.Services.AddChatClient(string.IsNullOrWhiteSpace(endpoint)
        ? new ChatClientSimulado()
        : Foundry.CriarChat(endpoint, builder.Configuration["Foundry:Deployment"] ?? "gpt-5.4-mini"))
    .UseFunctionInvocation(configure: f => f.MaximumIterationsPerRequest = 3);

var deploymentDeTranscricao = builder.Configuration["Foundry:DeploymentTranscricao"];
builder.Services.AddSingleton<ITranscritor>(string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(deploymentDeTranscricao)
    ? new TranscritorSimulado()
    : new TranscritorFoundry(Foundry.CriarAudio(endpoint, deploymentDeTranscricao)));

var app = builder.Build();

app.UseExceptionHandler();

app.MapGet("/saude", () => Results.Ok(new { status = "ok" }));

// ---------- Webhook da Meta ----------

// 1. Verificação: a Meta chama uma vez, ao cadastrar a URL, e espera o hub.challenge de volta
app.MapGet("/webhook", (HttpRequest request, IOptions<OpcoesWhatsApp> opcoes) =>
{
    var modo = request.Query["hub.mode"].ToString();
    var token = request.Query["hub.verify_token"].ToString();
    var desafio = request.Query["hub.challenge"].ToString();

    var tokenConfere = CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(opcoes.Value.VerifyToken));

    return modo == "subscribe" && tokenConfere
        ? Results.Text(desafio, "text/plain")
        : Results.StatusCode(StatusCodes.Status403Forbidden);
});

// 2. Eventos: valida a assinatura no corpo bruto, enfileira e responde 200 na hora
app.MapPost("/webhook", async (HttpRequest request, IOptions<OpcoesWhatsApp> opcoes, FilaDeEntrada fila,
    ILoggerFactory logs, CancellationToken ct) =>
{
    using var buffer = new MemoryStream();
    await request.Body.CopyToAsync(buffer, ct);
    var corpo = buffer.ToArray();

    if (!AssinaturaDaMeta.EhValida(corpo, request.Headers["X-Hub-Signature-256"], opcoes.Value.AppSecret))
        return Results.Unauthorized();

    var payload = JsonSerializer.Deserialize<PayloadDoWebhook>(corpo, JsonSerializerOptions.Web);
    var log = logs.CreateLogger("Webhook");

    foreach (var valor in payload?.Entry?.SelectMany(e => e.Changes ?? []).Where(c => c.Field == "messages").Select(c => c.Value) ?? [])
    {
        if (valor is null)
            continue;

        foreach (var mensagem in valor.Messages ?? [])
        {
            var contato = valor.Contacts?.FirstOrDefault(c =>
                (c.WaId is not null && c.WaId == mensagem.From) || (c.UserId is not null && c.UserId == mensagem.FromUserId))
                ?? valor.Contacts?.FirstOrDefault();
            await fila.EnfileirarAsync(new MensagemRecebida(mensagem, contato), ct);
        }

        foreach (var status in valor.Statuses ?? [])
            Status.Registrar(log, status);
    }

    return Results.Ok();
});

// ---------- API de administração (no exemplo, chave fixa; em produção, Entra ID) ----------

var admin = app.MapGroup("/admin").AddEndpointFilter(async (contexto, proximo) =>
{
    var esperada = contexto.HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Admin:ApiKey"] ?? "";
    var recebida = contexto.HttpContext.Request.Headers["X-Api-Key"].ToString();
    return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(recebida), Encoding.UTF8.GetBytes(esperada)) && esperada.Length > 0
        ? await proximo(contexto)
        : Results.Unauthorized();
});

// Notificação iniciada pela empresa: dentro da janela, texto; fora dela, template aprovado
admin.MapPost("/notificacoes/pedido-enviado", async (NotificacaoDePedido notificacao, Loja loja, RepositorioDeConversas conversas,
    ClienteWhatsApp whatsApp, TimeProvider relogio, CancellationToken ct) =>
{
    if (loja.ClientePorCodigo(notificacao.CodigoCliente) is not { Telefone: { } telefone } cliente)
        return Results.NotFound();

    var conversa = conversas.BuscarPorCliente(cliente.Codigo) ?? conversas.Obter(telefone);
    conversa.CodigoCliente = cliente.Codigo;
    if (conversa.Destinatario.Telefone is null && conversa.Destinatario.UserId is null)
        conversa.Destinatario = new Destinatario(telefone, null);

    // Opt-out é respeitado sempre: mandar mensagem para quem pediu para sair derruba a qualidade do número
    if (conversa.OptOut)
        return Results.Conflict(new { motivo = "Cliente pediu para não receber notificações." });

    var primeiroNome = cliente.Nome.Split(' ')[0];

    if (conversa.JanelaAberta(relogio.GetUtcNow()))
    {
        await whatsApp.EnviarTextoAsync(conversa.Destinatario,
            $"{primeiroNome}, seu pedido *{notificacao.Pedido}* saiu para entrega. Rastreio: {notificacao.Rastreio}", ct);
        return Results.Ok(new { enviadoComo = "texto" });
    }

    // Template "pedido_enviado" (categoria utility), aprovado no WhatsApp Manager:
    // "Olá, {{1}}! Seu pedido {{2}} saiu para entrega. Código de rastreio: {{3}}."
    await whatsApp.EnviarTemplateAsync(conversa.Destinatario, "pedido_enviado", "pt_BR",
        [primeiroNome, notificacao.Pedido.ToString(System.Globalization.CultureInfo.InvariantCulture), notificacao.Rastreio], ct);
    return Results.Ok(new { enviadoComo = "template" });
});

admin.MapGet("/atendimento", (IAtendimentoHumano atendimento) => Results.Ok(atendimento.Pendentes()));

// O atendente responde pelo mesmo número, dentro da janela de 24 horas
admin.MapPost("/atendimento/{chave}/responder", async (string chave, RespostaDoAtendente resposta, RepositorioDeConversas conversas,
    ClienteWhatsApp whatsApp, TimeProvider relogio, CancellationToken ct) =>
{
    if (conversas.Buscar(chave) is not { } conversa)
        return Results.NotFound();
    if (!conversa.JanelaAberta(relogio.GetUtcNow()))
        return Results.Conflict(new { motivo = "Janela de 24 horas fechada. Use um template." });

    await whatsApp.EnviarTextoAsync(conversa.Destinatario, resposta.Texto, ct);
    return Results.Ok();
});

// Devolve a conversa para o agente
admin.MapPost("/atendimento/{chave}/devolver", async (string chave, RepositorioDeConversas conversas, IAtendimentoHumano atendimento,
    ClienteWhatsApp whatsApp, TimeProvider relogio, CancellationToken ct) =>
{
    if (conversas.Buscar(chave) is not { } conversa)
        return Results.NotFound();

    conversa.Modo = Modo.Agente;
    atendimento.Concluir(chave);
    if (conversa.JanelaAberta(relogio.GetUtcNow()))
        await whatsApp.EnviarTextoAsync(conversa.Destinatario, "Atendimento encerrado. Se precisar, é só chamar: estou por aqui.", ct);
    return Results.Ok();
});

app.Run();
