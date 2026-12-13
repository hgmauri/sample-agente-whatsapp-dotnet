using System.ClientModel.Primitives;
using Azure.Identity;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Audio;
using OpenAI.Chat;

namespace WhatsApp.Agente.Infra;

/// <summary>Microsoft Foundry com Entra ID: nenhuma chave de API no código ou no appsettings.</summary>
public static class Foundry
{
    private static BearerTokenPolicy Politica() =>
        new(new DefaultAzureCredential(), "https://ai.azure.com/.default");

    private static OpenAIClientOptions Opcoes(string endpoint) =>
        new() { Endpoint = new Uri(new Uri(endpoint), "openai/v1/") };

#pragma warning disable OPENAI001
    public static IChatClient CriarChat(string endpoint, string deployment) =>
        new ChatClient(deployment, Politica(), Opcoes(endpoint)).AsIChatClient();

    public static AudioClient CriarAudio(string endpoint, string deployment) =>
        new(deployment, Politica(), Opcoes(endpoint));
#pragma warning restore OPENAI001
}
