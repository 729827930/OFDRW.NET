using System.Globalization;

namespace Ofdrw.Converter;

/// <summary>PDF simple-font single-byte encodings (WinAnsiEncoding / CP1252, MacRomanEncoding,
/// StandardEncoding) and /Differences Adobe Glyph List resolution.</summary>
internal static class PdfFontEncoding
{
    private static readonly char[] WinAnsiTable = BuildWinAnsi();
    private static readonly char[] MacRomanTable = BuildMacRoman();
    private static readonly char[] StandardTable = BuildStandard();

    internal static char[]? ResolveEncoding(PdfReader reader, PdfDict fontDict)
    {
        if (!fontDict.TryGetValue("Encoding", out var encObj))
            return WinAnsiTable;

        var resolved = reader.Resolve(encObj);
        if (resolved is PdfName encName)
            return BaseTable(encName.Value);

        if (resolved is PdfDict encDict)
        {
            var baseName = encDict.TryGetValue("BaseEncoding", out var bnObj) && reader.Resolve(bnObj) is PdfName bn
                ? bn.Value
                : "WinAnsiEncoding";
            var table = (char[])BaseTable(baseName).Clone();
            if (encDict.TryGetValue("Differences", out var diffObj) && reader.Resolve(diffObj) is PdfArray diff)
            {
                var code = 0;
                foreach (var item in diff.Items)
                {
                    var r = reader.Resolve(item);
                    if (r is PdfNumber num) code = (int)num.Value;
                    else if (r is PdfName gName && code is >= 0 and <= 255)
                    {
                        table[code] = ResolveGlyphName(gName.Value);
                        code++;
                    }
                }
            }
            return table;
        }

        return WinAnsiTable;
    }

    private static char[] BaseTable(string name) => name switch
    {
        "MacRomanEncoding" => MacRomanTable,
        "StandardEncoding" => StandardTable,
        _ => WinAnsiTable
    };

    private static char ResolveGlyphName(string name)
    {
        if (GlyphMap.TryGetValue(name, out var ch)) return ch;
        if (name.Length == 1) return name[0];
        if (name.StartsWith("uni", StringComparison.Ordinal) && name.Length == 7 &&
            ushort.TryParse(name.AsSpan(3, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var u16))
            return (char)u16;
        if (name.Length >= 5 && name[0] == 'u' &&
            int.TryParse(name.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cp) &&
            cp is >= 0 and <= 0xFFFF)
            return (char)cp;
        return '\0';
    }

    private static char[] BuildWinAnsi()
    {
        var t = new char[256];
        for (var i = 0; i < 256; i++) t[i] = (char)i;
        // CP1252 0x80..0x9F overrides
        t[0x80] = '\u20AC'; t[0x82] = '\u201A'; t[0x83] = '\u0192'; t[0x84] = '\u201E';
        t[0x85] = '\u2026'; t[0x86] = '\u2020'; t[0x87] = '\u2021'; t[0x88] = '\u02C6';
        t[0x89] = '\u2030'; t[0x8A] = '\u0160'; t[0x8B] = '\u2039'; t[0x8C] = '\u0152';
        t[0x8E] = '\u017D'; t[0x91] = '\u2018'; t[0x92] = '\u2019'; t[0x93] = '\u201C';
        t[0x94] = '\u201D'; t[0x95] = '\u2022'; t[0x96] = '\u2013'; t[0x97] = '\u2014';
        t[0x98] = '\u02DC'; t[0x99] = '\u2122'; t[0x9A] = '\u0161'; t[0x9B] = '\u203A';
        t[0x9C] = '\u0153'; t[0x9E] = '\u017E'; t[0x9F] = '\u0178';
        return t;
    }

    private static char[] BuildMacRoman()
    {
        var t = new char[256];
        for (var i = 0; i < 128; i++) t[i] = (char)i;
        char[] hi =
        [
            '\u00C4', '\u00C5', '\u00C7', '\u00C9', '\u00D1', '\u00D6', '\u00DC', '\u00E1',
            '\u00E0', '\u00E2', '\u00E4', '\u00E3', '\u00E5', '\u00E7', '\u00E9', '\u00E8',
            '\u00EA', '\u00EB', '\u00ED', '\u00EC', '\u00EE', '\u00EF', '\u00F1', '\u00F3',
            '\u00F2', '\u00F4', '\u00F6', '\u00F5', '\u00FA', '\u00F9', '\u00FB', '\u00FC',
            '\u2020', '\u00B0', '\u00A2', '\u00A3', '\u00A7', '\u2022', '\u00B6', '\u00DF',
            '\u00AE', '\u00A9', '\u2122', '\u00B4', '\u00A8', '\u2260', '\u00C6', '\u00D8',
            '\u221E', '\u00B1', '\u2264', '\u2265', '\u00A5', '\u00B5', '\u2202', '\u2211',
            '\u220F', '\u03C0', '\u222B', '\u00AA', '\u00BA', '\u03A9', '\u00E6', '\u00F8',
            '\u00BF', '\u00A1', '\u00AC', '\u221A', '\u0192', '\u2248', '\u2206', '\u00AB',
            '\u00BB', '\u2026', '\u00A0', '\u00C0', '\u00C3', '\u00D5', '\u0152', '\u0153',
            '\u2013', '\u2014', '\u201C', '\u201D', '\u2018', '\u2019', '\u00F7', '\u25CA',
            '\u00FF', '\u0178', '\u2044', '\u20AC', '\u2039', '\u203A', '\uFB01', '\uFB02',
            '\u2021', '\u00B7', '\u201A', '\u201E', '\u2030', '\u00C2', '\u00CA', '\u00C1',
            '\u00CB', '\u00C8', '\u00CD', '\u00CE', '\u00CF', '\u00CC', '\u00D3', '\u00D4',
            '\uF8FF', '\u00D2', '\u00DA', '\u00DB', '\u00D9', '\u0131', '\u02C6', '\u02DC',
            '\u00AF', '\u02D8', '\u02D9', '\u02DA', '\u00B8', '\u02DD', '\u02DB', '\u02C7'
        ];
        Array.Copy(hi, 0, t, 128, 128);
        return t;
    }

    private static char[] BuildStandard()
    {
        var t = new char[256];
        for (var i = 0; i < 128; i++) t[i] = (char)i;
        t[0x27] = '\u2019'; t[0x60] = '\u2018';
        t[0xA1] = '\u00A1'; t[0xA2] = '\u00A2'; t[0xA3] = '\u00A3'; t[0xA4] = '\u2044';
        t[0xA5] = '\u00A5'; t[0xA6] = '\u0192'; t[0xA7] = '\u00A7'; t[0xA8] = '\u00A4';
        t[0xA9] = '\''; t[0xAA] = '\u201C'; t[0xAB] = '\u00AB'; t[0xAC] = '\u2039';
        t[0xAD] = '\u203A'; t[0xAE] = '\uFB01'; t[0xAF] = '\uFB02'; t[0xB1] = '\u2013';
        t[0xB2] = '\u2020'; t[0xB3] = '\u2021'; t[0xB4] = '\u00B7'; t[0xB6] = '\u00B6';
        t[0xB7] = '\u2022'; t[0xB8] = '\u201A'; t[0xB9] = '\u201E'; t[0xBA] = '\u201D';
        t[0xBB] = '\u00BB'; t[0xBC] = '\u2026'; t[0xBD] = '\u2030'; t[0xBF] = '\u00BF';
        t[0xE1] = '\u00C6'; t[0xE3] = '\u00AA'; t[0xE8] = '\u0141'; t[0xE9] = '\u00D8';
        t[0xEA] = '\u0152'; t[0xEB] = '\u00BA'; t[0xF1] = '\u00E6'; t[0xF5] = '\u0131';
        t[0xF8] = '\u0142'; t[0xF9] = '\u00F8'; t[0xFA] = '\u0153'; t[0xFB] = '\u00DF';
        return t;
    }

    private static readonly Dictionary<string, char> GlyphMap = new(StringComparer.Ordinal)
    {
        ["space"] = ' ', ["exclam"] = '!', ["quotedbl"] = '"', ["numbersign"] = '#', ["dollar"] = '$',
        ["percent"] = '%', ["ampersand"] = '&', ["quotesingle"] = '\'', ["parenleft"] = '(', ["parenright"] = ')',
        ["asterisk"] = '*', ["plus"] = '+', ["comma"] = ',', ["hyphen"] = '-', ["minus"] = '\u2212',
        ["period"] = '.', ["slash"] = '/', ["zero"] = '0', ["one"] = '1', ["two"] = '2', ["three"] = '3',
        ["four"] = '4', ["five"] = '5', ["six"] = '6', ["seven"] = '7', ["eight"] = '8', ["nine"] = '9',
        ["colon"] = ':', ["semicolon"] = ';', ["less"] = '<', ["equal"] = '=', ["greater"] = '>',
        ["question"] = '?', ["at"] = '@', ["bracketleft"] = '[', ["backslash"] = '\\', ["bracketright"] = ']',
        ["asciicircum"] = '^', ["underscore"] = '_', ["grave"] = '`', ["braceleft"] = '{', ["bar"] = '|',
        ["braceright"] = '}', ["asciitilde"] = '~', ["nbspace"] = '\u00A0', ["exclamdown"] = '\u00A1',
        ["cent"] = '\u00A2', ["sterling"] = '\u00A3', ["currency"] = '\u00A4', ["yen"] = '\u00A5',
        ["brokenbar"] = '\u00A6', ["section"] = '\u00A7', ["dieresis"] = '\u00A8', ["copyright"] = '\u00A9',
        ["ordfeminine"] = '\u00AA', ["guillemotleft"] = '\u00AB', ["logicalnot"] = '\u00AC', ["registered"] = '\u00AE',
        ["macron"] = '\u00AF', ["degree"] = '\u00B0', ["plusminus"] = '\u00B1', ["twosuperior"] = '\u00B2',
        ["threesuperior"] = '\u00B3', ["acute"] = '\u00B4', ["mu"] = '\u00B5', ["paragraph"] = '\u00B6',
        ["periodcentered"] = '\u00B7', ["cedilla"] = '\u00B8', ["onesuperior"] = '\u00B9', ["ordmasculine"] = '\u00BA',
        ["guillemotright"] = '\u00BB', ["onequarter"] = '\u00BC', ["onehalf"] = '\u00BD', ["threequarters"] = '\u00BE',
        ["questiondown"] = '\u00BF', ["multiply"] = '\u00D7', ["divide"] = '\u00F7',
        ["Agrave"] = '\u00C0', ["Aacute"] = '\u00C1', ["Acircumflex"] = '\u00C2', ["Atilde"] = '\u00C3',
        ["Adieresis"] = '\u00C4', ["Aring"] = '\u00C5', ["AE"] = '\u00C6', ["Ccedilla"] = '\u00C7',
        ["Egrave"] = '\u00C8', ["Eacute"] = '\u00C9', ["Ecircumflex"] = '\u00CA', ["Edieresis"] = '\u00CB',
        ["Igrave"] = '\u00CC', ["Iacute"] = '\u00CD', ["Icircumflex"] = '\u00CE', ["Idieresis"] = '\u00CF',
        ["Eth"] = '\u00D0', ["Ntilde"] = '\u00D1', ["Ograve"] = '\u00D2', ["Oacute"] = '\u00D3',
        ["Ocircumflex"] = '\u00D4', ["Otilde"] = '\u00D5', ["Odieresis"] = '\u00D6', ["Oslash"] = '\u00D8',
        ["Ugrave"] = '\u00D9', ["Uacute"] = '\u00DA', ["Ucircumflex"] = '\u00DB', ["Udieresis"] = '\u00DC',
        ["Yacute"] = '\u00DD', ["Thorn"] = '\u00DE', ["germandbls"] = '\u00DF',
        ["agrave"] = '\u00E0', ["aacute"] = '\u00E1', ["acircumflex"] = '\u00E2', ["atilde"] = '\u00E3',
        ["adieresis"] = '\u00E4', ["aring"] = '\u00E5', ["ae"] = '\u00E6', ["ccedilla"] = '\u00E7',
        ["egrave"] = '\u00E8', ["eacute"] = '\u00E9', ["ecircumflex"] = '\u00EA', ["edieresis"] = '\u00EB',
        ["igrave"] = '\u00EC', ["iacute"] = '\u00ED', ["icircumflex"] = '\u00EE', ["idieresis"] = '\u00EF',
        ["eth"] = '\u00F0', ["ntilde"] = '\u00F1', ["ograve"] = '\u00F2', ["oacute"] = '\u00F3',
        ["ocircumflex"] = '\u00F4', ["otilde"] = '\u00F5', ["odieresis"] = '\u00F6', ["oslash"] = '\u00F8',
        ["ugrave"] = '\u00F9', ["uacute"] = '\u00FA', ["ucircumflex"] = '\u00FB', ["udieresis"] = '\u00FC',
        ["yacute"] = '\u00FD', ["thorn"] = '\u00FE', ["ydieresis"] = '\u00FF',
        ["Euro"] = '\u20AC', ["endash"] = '\u2013', ["emdash"] = '\u2014', ["quoteleft"] = '\u2018',
        ["quoteright"] = '\u2019', ["quotedblleft"] = '\u201C', ["quotedblright"] = '\u201D',
        ["bullet"] = '\u2022', ["ellipsis"] = '\u2026', ["dagger"] = '\u2020', ["daggerdbl"] = '\u2021',
        ["perthousand"] = '\u2030', ["trademark"] = '\u2122', ["guilsinglleft"] = '\u2039', ["guilsinglright"] = '\u203A',
        ["quotesinglbase"] = '\u201A', ["quotedblbase"] = '\u201E', ["fraction"] = '\u2044', ["florin"] = '\u0192',
        ["OE"] = '\u0152', ["oe"] = '\u0153', ["Scaron"] = '\u0160', ["scaron"] = '\u0161',
        ["Zcaron"] = '\u017D', ["zcaron"] = '\u017E', ["Ydieresis"] = '\u0178', ["Lslash"] = '\u0141',
        ["lslash"] = '\u0142', ["dotlessi"] = '\u0131', ["circumflex"] = '\u02C6', ["tilde"] = '\u02DC',
        ["fi"] = '\uFB01', ["fl"] = '\uFB02', ["lessorequal"] = '\u2264', ["greaterequal"] = '\u2265',
        ["notequal"] = '\u2260', ["approxequal"] = '\u2248', ["infinity"] = '\u221E', ["partialdiff"] = '\u2202',
        ["summation"] = '\u2211', ["product"] = '\u220F', ["integral"] = '\u222B', ["radical"] = '\u221A',
        ["pi"] = '\u03C0', ["Omega"] = '\u03A9', ["Delta"] = '\u2206'
    };
}
