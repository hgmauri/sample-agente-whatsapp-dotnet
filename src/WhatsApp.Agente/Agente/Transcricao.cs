using System.Text;
using OpenAI.Audio;

namespace WhatsApp.Agente.Agente;

/// <summary>No Brasil, muita gente manda áudio em vez de texto. O agente transcreve e trata como mensagem escrita.</summary>
public interface ITranscritor
{
    Task<string?> TranscreverAsync(byte[] audio, string? mimeType, CancellationToken ct);
}

/// <summary>Transcrição com um deployment de speech-to-text no Microsoft Foundry.</summary>
public sealed class TranscritorFoundry(AudioClient audio) : ITranscritor
{
    public async Task<string?> TranscreverAsync(byte[] conteudo, string? mimeType, CancellationToken ct)
    {
        // O WhatsApp envia áudio de voz em OGG/Opus
        using var stream = new MemoryStream(conteudo);
        var resultado = await audio.TranscribeAudioAsync(stream, "audio.ogg",
            new AudioTranscriptionOptions { Language = "pt" }, ct);
        return resultado.Value.Text;
    }
}

/// <summary>Modo simulado: o "áudio" do simulador da Meta é o próprio texto em UTF-8.</summary>
public sealed class TranscritorSimulado : ITranscritor
{
    public Task<string?> TranscreverAsync(byte[] audio, string? mimeType, CancellationToken ct) =>
        Task.FromResult<string?>(Encoding.UTF8.GetString(audio));
}
