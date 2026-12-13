using System.Text;
using System.Text.RegularExpressions;

namespace WhatsApp.Agente.Agente;

/// <summary>
/// Modelos escrevem em Markdown. O WhatsApp usa outra marcação: *negrito*, _itálico_, ~tachado~, ```monoespaçado```.
/// Sem essa conversão, o cliente vê asteriscos duplos e cerquilhas no meio da resposta.
/// </summary>
public static partial class FormatoWhatsApp
{
    public static string Converter(string markdown)
    {
        var texto = Negrito().Replace(markdown, "*$1*");          // **x** -> *x*
        texto = Titulo().Replace(texto, "*$1*");                  // ## Título -> *Título*
        texto = Link().Replace(texto, "$1: $2");                  // [texto](url) -> texto: url
        texto = Marcador().Replace(texto, "• ");                  // - item / * item -> • item
        return texto.Trim();
    }

    /// <summary>Quebra respostas longas no limite do WhatsApp, preferindo o fim de um parágrafo.</summary>
    public static IEnumerable<string> Dividir(string texto, int limite)
    {
        while (texto.Length > limite)
        {
            var corte = texto.LastIndexOf("\n\n", limite, StringComparison.Ordinal);
            if (corte <= 0)
                corte = texto.LastIndexOf(' ', limite - 1);
            if (corte <= 0)
                corte = limite;

            yield return texto[..corte].Trim();
            texto = texto[corte..].Trim();
        }

        if (texto.Length > 0)
            yield return texto;
    }

    /// <summary>Normaliza comandos: "Sair", " sair!" e "SAIR" são o mesmo comando.</summary>
    public static string Comando(string texto)
    {
        var limpo = new StringBuilder();
        foreach (var c in texto.Trim())
            if (char.IsLetter(c))
                limpo.Append(char.ToUpperInvariant(c));
        return limpo.ToString();
    }

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex Negrito();

    [GeneratedRegex(@"^#{1,6}\s+(.+)$", RegexOptions.Multiline)]
    private static partial Regex Titulo();

    [GeneratedRegex(@"\[([^\]]+)\]\((https?://[^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^\s*[-*]\s+", RegexOptions.Multiline)]
    private static partial Regex Marcador();
}
