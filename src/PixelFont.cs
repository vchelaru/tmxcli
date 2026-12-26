namespace TmxCli;

/// <summary>A 5x7 pixel font for printable ASCII. Other characters show as "?".</summary>
static class PixelFont
{
    /// <summary>From the top of a capital to the baseline.</summary>
    public const int Height = 7;
    /// <summary>With the row below the baseline that g, j, p, q and y reach into.</summary>
    public const int FullHeight = 8;
    /// <summary>A character and the gap after it.</summary>
    public const int Advance = 6;

    // Five columns per character from the space on, a byte each, with the top pixel in the lowest bit.
    static readonly byte[] Columns = Convert.FromHexString(
        "0000000000" + "00005F0000" + "0007000700" + "147F147F14" + "242A7F2A12" + "2313086462" + "3649562050" + "0005030000" + //  !"#$%&'
        "001C224100" + "0041221C00" + "2A1C7F1C2A" + "08083E0808" + "0050300000" + "0808080808" + "0060600000" + "2010080402" + // ()*+,-./
        "3E4141413E" + "00427F4000" + "4261514946" + "2141454B31" + "1814127F10" + "2745454539" + "3C4A494930" + "0171090503" + // 01234567
        "3649494936" + "064949291E" + "0036360000" + "0056360000" + "0814224100" + "1414141414" + "0041221408" + "0201510906" + // 89:;<=>?
        "324979413E" + "7E1111117E" + "7F49494936" + "3E41414122" + "7F4141221C" + "7F49494941" + "7F09090901" + "3E4149497A" + // @ABCDEFG
        "7F0808087F" + "00417F4100" + "2040413F01" + "7F08142241" + "7F40404040" + "7F020C027F" + "7F0408107F" + "3E4141413E" + // HIJKLMNO
        "7F09090906" + "3E4151215E" + "7F09192946" + "4649494931" + "01017F0101" + "3F4040403F" + "1F2040201F" + "3F4038403F" + // PQRSTUVW
        "6314081463" + "0708700807" + "6151494543" + "007F414100" + "0204081020" + "0041417F00" + "0402010204" + "4040404040" + // XYZ[\]^_
        "0001020400" + "2054545478" + "7F48444438" + "3844444420" + "384444487F" + "3854545418" + "087E090102" + "18A4A4A47C" + // `abcdefg
        "7F08040478" + "00447D4000" + "4080847D00" + "7F10284400" + "00417F4000" + "7C04180478" + "7C08040478" + "3844444438" + // hijklmno
        "FC24242418" + "18242418FC" + "7C08040408" + "4854545420" + "043F444020" + "3C4040207C" + "1C2040201C" + "3C4030403C" + // pqrstuvw
        "4428102844" + "1CA0A0A07C" + "4464544C44" + "0008364100" + "00007F0000" + "0041360800" + "0804081008");                  // xyz{|}~

    public static int Width(string text) => text.Length * Advance - 1;

    public static bool IsInk(string text, int x, int y)
    {
        var column = x % Advance;
        var c = text[x / Advance] is >= ' ' and <= '~' and var known ? known : '?';
        return column < 5 && (Columns[(c - ' ') * 5 + column] >> y & 1) != 0;
    }
}
