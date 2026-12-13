using System.Security.Cryptography;
using System.Text;

namespace WhatsApp.Agente.WhatsApp;

/// <summary>
/// A Meta assina cada webhook com HMAC SHA-256 do corpo BRUTO, usando o App Secret.
/// Sem essa validação, qualquer um que descobrir a URL consegue mandar mensagens falsas para o seu agente.
/// </summary>
public static class AssinaturaDaMeta
{
    private const string Prefixo = "sha256=";

    public static bool EhValida(ReadOnlySpan<byte> corpo, string? cabecalho, string appSecret)
    {
        if (string.IsNullOrEmpty(cabecalho) || !cabecalho.StartsWith(Prefixo, StringComparison.Ordinal))
            return false;

        byte[] recebida;
        try
        {
            recebida = Convert.FromHexString(cabecalho.AsSpan(Prefixo.Length));
        }
        catch (FormatException)
        {
            return false;
        }

        var esperada = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), corpo);

        // Comparação em tempo constante: não vaza quantos bytes estavam certos
        return CryptographicOperations.FixedTimeEquals(esperada, recebida);
    }

    public static string Calcular(ReadOnlySpan<byte> corpo, string appSecret) =>
        Prefixo + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), corpo));
}
