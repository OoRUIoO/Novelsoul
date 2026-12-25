using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Novelsoul;

/// <summary>Encoding selection for smart TXT import.</summary>
public enum TxtEncodingOption
{
    Auto,
    Utf8,
    Gb18030,
    Utf16,
    ShiftJis
}

/// <summary>Whether smart TXT import creates a new novel or appends chapters to the current novel.</summary>
public enum TxtImportMode
{
    CreateNewBook,
    AppendToCurrent
}

/// <summary>One chapter split out during smart TXT import preview.</summary>
public sealed record TxtChapterDraft(int Index, string Title, string Text, int CharCount, string? VolumeTitle = null);

/// <summary>Full decoded and split preview of a TXT file prior to committing into a <see cref="Book"/>.</summary>
public sealed record TxtImportPreview(
    string BookTitle,
    string DetectedEncoding,
    TxtEncodingOption AppliedOption,
    int CleanedNullCount,
    bool HasReplacementChars,
    int TotalCharCount,
    IReadOnlyList<TxtChapterDraft> Chapters);

/// <summary>
/// Pure C# smart TXT importer (no AI, no WPF, zero external NuGet dependencies):
/// auto-detects UTF-8 BOM / UTF-16 LE &amp; BE / strict UTF-8 / GB18030 (GBK) / Shift-JIS,
/// rejects genuine binary files while tolerating and stripping stray '\0' bytes,
/// and splits multi-format Chinese/Japanese/English webnovel chapters without dropping text.
/// Legacy <see cref="ManuscriptText.ReadChapter"/> stays untouched for strict single-chapter import.
/// </summary>
public static class TxtBookImporter
{
    private const int MaxHeadingLength = 80;
    private const int MaxSpecialHeadingLength = 60;
    private const string PreludeChapterTitle = "序章 / 引言";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly UTF8Encoding LenientUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
    private static readonly UnicodeEncoding StrictUtf16Le = new(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
    private static readonly UnicodeEncoding StrictUtf16Be = new(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);
    private static readonly UnicodeEncoding LenientUtf16Le = new(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: false);
    private static readonly UnicodeEncoding LenientUtf16Be = new(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: false);

    private static readonly Regex StandaloneVolumeRx = new(
        @"^(?:第\s*[零一二三四五六七八九十百千万两〇0-9]+\s*[卷部]|卷\s*[零一二三四五六七八九十百千万两〇0-9]+|Volume\s+[0-9IVXLCDM]+|Vol\.?\s*[0-9IVXLCDM]+)(?:$|[\s　:：\-—·]+[^\r\n。！？；，]{1,40}$)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex VolumePrefixInChapterRx = new(
        @"^((?:第\s*[零一二三四五六七八九十百千万两〇0-9]+\s*[卷部篇集]|卷\s*[零一二三四五六七八九十百千万两〇0-9]+)(?:[\s　:：\-—·]+[^\r\n，。！？；]{1,24})?)[\s　]+(第\s*[零一二三四五六七八九十百千万两〇0-9]+\s*[章回节话話幕集].*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex NumberedChapterRx = new(
        @"^(?:(?:第\s*[零一二三四五六七八九十百千万两〇0-9]+\s*[卷部篇集]|卷\s*[零一二三四五六七八九十百千万两〇0-9]+)(?:[\s　:：\-—·]+[^\r\n，。！？；]{1,24})?[\s　]+)?第\s*[零一二三四五六七八九十百千万两〇0-9]+\s*[章回节话話幕集](?:$|[\s　:：\-—·、.|｜【\[（(].*|(?![的之中里上下前后左右内外])[^\r\n。！？；，]{1,30}$)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SpecialChapterRx = new(
        @"^(?:序章|序幕|楔子|引子|尾声|终章|番外篇|番外|后记|完本感言|プロローグ|エピローグ|Prologue|Epilogue)(?:$|[\s　:：\-—·0-9一二三四五六七八九十（(【\[].*)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex EnglishChapterRx = new(
        @"^Chapter\s+[0-9IVXLCDM]+(?:$|[\s:.\-—].*)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // High-frequency simplified Chinese characters used to disambiguate GB18030 vs Shift-JIS when both decode cleanly.
    private static readonly HashSet<char> CommonChineseChars = new(
        "的一是在不人有我他这个们中来上大为和国地到以说时要就出会可也你对生能而子那得于着下自之年过发后作里用道行所然家种事成方多经么去法学如都同现当没动面起看定天分还进好小部其些主样理心她本前开但因只从想实日军者意无力它与长把机十民第公此已工使情明性知全三又关点正业外将两高间由问很最重并物手应战向头文体政美相见被利什二等产或新己制身果加西斯月话合回特代内信表化老给世位次度门任常先海通教儿原东声提立及比员解水名真论处走义各入几口认条平系气题活尔更别打女变四神总何电数安少报才结反受目太量再感建务做接必场件计管期市直德资命山金指克许统区保至队形社便空决治展马科司五基眼书非则听白却界达光放强即像难且权思王象完设式色路记南品住告类求据程北边死张该交规万取拉格望觉术领共师观清今切院让识候带导争运笑飞风步改收根干造言联持组每济车亲极林服快办议往元英士证近失转夫令准布始怎呢存未远叫台单影具罗字爱击流备兵连调深商算质团集百需价花党华城石级整府离况亚请技际约示复病息究线似官火断精满支视消越器容照须九增研写称企八功吗包片史委乎查轻易早曾除农找装广显吧阿李标谈吃图念六引历首医局突专费号尽另周较注语仅考落青随选列武红响虽推势参希古众构房半节土投某案黑维革划敌致陈律足态护七兴派孩验责营星够章音跟志底站严巴例防族供效续施留讲型料终答紧黄绝奇察母京段依批群项故按河米围江织害斗双境客纪采举杀攻父苏密低朝友诉止细愿千值仍男爪卷回节幕");

    private static readonly byte[][] BinaryMagicHeaders =
    {
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, // PNG
        new byte[] { 0x50, 0x4B, 0x03, 0x04 },                         // ZIP / DOCX / EPUB
        new byte[] { 0x50, 0x4B, 0x05, 0x06 },                         // Empty ZIP
        new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D },                   // %PDF-
        new byte[] { 0x4D, 0x5A },                                     // PE / MZ
        new byte[] { 0x47, 0x49, 0x46, 0x38 },                         // GIF8
        new byte[] { 0xFF, 0xD8, 0xFF },                               // JPEG
        new byte[] { 0x52, 0x61, 0x72, 0x21 },                         // RAR!
        new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C },             // 7z
        new byte[] { 0x1F, 0x8B },                                     // GZIP
        new byte[] { 0x7F, 0x45, 0x4C, 0x46 },                         // ELF
    };

    static TxtBookImporter()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static TxtImportPreview ParseFile(string path, TxtEncodingOption encoding = TxtEncodingOption.Auto)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("文件路径不能为空。", nameof(path));
        byte[] bytes = File.ReadAllBytes(path);
        string defaultTitle = Path.GetFileNameWithoutExtension(path);
        return ParseBytes(bytes, defaultTitle, encoding);
    }

    public static TxtImportPreview ParseBytes(byte[] bytes, string? defaultTitle, TxtEncodingOption encoding = TxtEncodingOption.Auto)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));
        string bookTitle = string.IsNullOrWhiteSpace(defaultTitle) ? "未命名小说" : defaultTitle.Trim();

        if (bytes.Length == 0)
        {
            var emptyChapters = new List<TxtChapterDraft> { new(1, bookTitle, "", 0) };
            return new TxtImportPreview(bookTitle, "UTF-8", encoding, 0, false, 0, emptyChapters);
        }

        if (HasBinaryMagic(bytes))
            throw new InvalidDataException(Localization.T("Txt.BinaryRejected"));

        (string decodedText, string detectedName, int cleanedNulls) = Decode(bytes, encoding);
        bool hasReplacement = decodedText.Contains('\uFFFD');
        List<TxtChapterDraft> chapters = SplitChapters(decodedText, bookTitle);
        int totalChars = chapters.Sum(ch => ch.CharCount);

        return new TxtImportPreview(
            bookTitle,
            detectedName,
            encoding,
            cleanedNulls,
            hasReplacement,
            totalChars,
            chapters);
    }

    public static List<Entry> CreateEntries(TxtImportPreview preview) =>
        CreateEntries(preview, targetBook: null);

    public static List<Entry> CreateEntries(TxtImportPreview preview, Book? targetBook)
    {
        var list = new List<Entry>(preview.Chapters.Count);
        foreach (TxtChapterDraft ch in preview.Chapters)
        {
            string title = string.IsNullOrWhiteSpace(ch.Title) ? $"第{ch.Index}章" : ch.Title.Trim();
            Guid? volumeId = null;
            if (targetBook != null && !string.IsNullOrWhiteSpace(ch.VolumeTitle))
            {
                BookVolume vol = VolumeOutlineModel.FindOrCreateVolumeByTitle(targetBook, ch.VolumeTitle);
                volumeId = vol.Id;
            }
            list.Add(new Entry
            {
                Kind = "章节",
                Title = title,
                Text = ch.Text ?? "",
                VolumeId = volumeId
            });
        }
        return list;
    }

    public static Book CreateBook(TxtImportPreview preview, string? overrideTitle = null)
    {
        string title = string.IsNullOrWhiteSpace(overrideTitle)
            ? (string.IsNullOrWhiteSpace(preview.BookTitle) ? "未命名小说" : preview.BookTitle.Trim())
            : overrideTitle.Trim();
        var book = new Book
        {
            Title = title,
            Knowledge = new KnowledgeBase()
        };
        book.Entries.AddRange(CreateEntries(preview, book));
        return book;
    }

    public static bool IsStandaloneVolumeHeadingLine(string trimmedLine)
    {
        if (string.IsNullOrEmpty(trimmedLine) || trimmedLine.Length > MaxSpecialHeadingLength)
            return false;
        char first = trimmedLine[0];
        if (first is '“' or '"' or '「' or '『' or '（' or '(')
            return false;
        if (trimmedLine.EndsWith('。'))
            return false;
        if (NumberedChapterRx.IsMatch(trimmedLine))
            return false;
        return StandaloneVolumeRx.IsMatch(trimmedLine);
    }

    public static bool IsChapterHeadingLine(string trimmedLine)
    {
        if (string.IsNullOrEmpty(trimmedLine) || trimmedLine.Length > MaxHeadingLength)
            return false;
        char first = trimmedLine[0];
        if (first is '“' or '"' or '「' or '『' or '（' or '(')
            return false;
        if (trimmedLine.EndsWith('。'))
            return false;

        if (NumberedChapterRx.IsMatch(trimmedLine))
            return true;
        if (trimmedLine.Length <= MaxSpecialHeadingLength && SpecialChapterRx.IsMatch(trimmedLine))
            return true;
        if (EnglishChapterRx.IsMatch(trimmedLine))
            return true;
        return false;
    }

    public static List<TxtChapterDraft> SplitChapters(string text, string fallbackTitle)
    {
        string safeFallback = string.IsNullOrWhiteSpace(fallbackTitle) ? "未命名章节" : fallbackTitle.Trim();
        if (string.IsNullOrEmpty(text))
            return new List<TxtChapterDraft> { new(1, safeFallback, "", 0) };

        var chapters = new List<TxtChapterDraft>();
        var preludeLines = new List<string>();
        string? currentTitle = null;
        string? currentVolume = null;
        string? activeVolume = null;
        var currentLines = new List<string>();
        bool foundAnyHeading = false;

        using (var reader = new StringReader(text))
        {
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (IsStandaloneVolumeHeadingLine(trimmed))
                {
                    if (foundAnyHeading && currentTitle != null)
                    {
                        chapters.Add(MakeDraft(chapters.Count + 1, currentTitle, JoinBodyLines(currentLines), currentVolume));
                        currentTitle = null;
                        currentLines.Clear();
                    }
                    activeVolume = trimmed;
                    continue;
                }

                if (IsChapterHeadingLine(trimmed))
                {
                    string chapterTitle = trimmed;
                    string? chapterVolume = activeVolume;
                    Match prefixMatch = VolumePrefixInChapterRx.Match(trimmed);
                    if (prefixMatch.Success)
                    {
                        chapterVolume = prefixMatch.Groups[1].Value.Trim();
                        activeVolume = chapterVolume;
                        chapterTitle = trimmed;
                    }

                    if (!foundAnyHeading)
                    {
                        foundAnyHeading = true;
                        string preludeBody = JoinBodyLines(preludeLines);
                        if (!string.IsNullOrWhiteSpace(preludeBody))
                        {
                            chapters.Add(MakeDraft(chapters.Count + 1, PreludeChapterTitle, preludeBody, null));
                        }
                    }
                    else if (currentTitle != null)
                    {
                        chapters.Add(MakeDraft(chapters.Count + 1, currentTitle, JoinBodyLines(currentLines), currentVolume));
                    }

                    currentTitle = chapterTitle;
                    currentVolume = chapterVolume;
                    currentLines.Clear();
                }
                else
                {
                    if (!foundAnyHeading) preludeLines.Add(line);
                    else currentLines.Add(line);
                }
            }
        }

        if (!foundAnyHeading)
        {
            string wholeBody = JoinBodyLines(preludeLines);
            chapters.Add(MakeDraft(1, safeFallback, wholeBody, activeVolume));
        }
        else if (currentTitle != null)
        {
            chapters.Add(MakeDraft(chapters.Count + 1, currentTitle, JoinBodyLines(currentLines), currentVolume));
        }

        return chapters;
    }

    private static TxtChapterDraft MakeDraft(int index, string title, string body, string? volumeTitle = null) =>
        new(index, title, body, CountNonWhitespace(body), volumeTitle);

    private static string JoinBodyLines(List<string> lines)
    {
        int start = 0;
        while (start < lines.Count && string.IsNullOrWhiteSpace(lines[start])) start++;
        int end = lines.Count - 1;
        while (end >= start && string.IsNullOrWhiteSpace(lines[end])) end--;
        if (start > end) return "";
        if (start == 0 && end == lines.Count - 1)
            return string.Join(Environment.NewLine, lines);
        var sb = new StringBuilder();
        for (int i = start; i <= end; i++)
        {
            if (i > start) sb.Append(Environment.NewLine);
            sb.Append(lines[i]);
        }
        return sb.ToString();
    }

    public static int CountNonWhitespace(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int count = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i])) count++;
        }
        return count;
    }

    private static bool HasBinaryMagic(byte[] bytes)
    {
        foreach (byte[] magic in BinaryMagicHeaders)
        {
            if (bytes.Length >= magic.Length && bytes.AsSpan(0, magic.Length).SequenceEqual(magic))
                return true;
        }
        return false;
    }

    private static (string Text, string EncodingName, int CleanedNulls) Decode(byte[] bytes, TxtEncodingOption option)
    {
        bool hasUtf8Bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        bool hasUtf16LeBom = bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE;
        bool hasUtf16BeBom = bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF;

        if (option == TxtEncodingOption.Utf16)
        {
            bool bigEndian = hasUtf16BeBom;
            int offset = (hasUtf16LeBom || hasUtf16BeBom) ? 2 : 0;
            if (!hasUtf16LeBom && !hasUtf16BeBom)
                bigEndian = LooksLikeBigEndianUtf16(bytes);
            string raw = (bigEndian ? LenientUtf16Be : LenientUtf16Le).GetString(bytes, offset, bytes.Length - offset);
            return CleanAndValidateDecodedUtf16(raw, bigEndian ? "UTF-16 BE" : "UTF-16 LE");
        }

        if (option == TxtEncodingOption.Auto)
        {
            if (hasUtf16LeBom || hasUtf16BeBom)
            {
                bool bigEndian = hasUtf16BeBom;
                try
                {
                    string raw = (bigEndian ? StrictUtf16Be : StrictUtf16Le).GetString(bytes, 2, bytes.Length - 2);
                    return CleanAndValidateDecodedUtf16(raw, bigEndian ? "UTF-16 BE" : "UTF-16 LE");
                }
                catch (DecoderFallbackException)
                {
                    throw new InvalidDataException(Localization.T("Txt.BinaryRejected"));
                }
            }

            if (TryDetectBomlessUtf16(bytes, out string bomlessText, out string bomlessName, out int bomlessNulls))
            {
                return (bomlessText, bomlessName, bomlessNulls);
            }
        }

        // Non-UTF-16 stream: validate binary ratio and strip stray 0x00 bytes before multi-byte decoding.
        (byte[] cleanBytes, int cleanedNulls) = RejectBinaryAndStripNulls(bytes);
        int bomOffset = (hasUtf8Bom && cleanBytes.Length >= 3 &&
                         cleanBytes[0] == 0xEF && cleanBytes[1] == 0xBB && cleanBytes[2] == 0xBF) ? 3 : 0;

        if (option == TxtEncodingOption.Utf8)
        {
            string text = LenientUtf8.GetString(cleanBytes, bomOffset, cleanBytes.Length - bomOffset);
            return (StripLeadingBomChar(text), hasUtf8Bom ? "UTF-8 (BOM)" : "UTF-8", cleanedNulls);
        }

        if (option == TxtEncodingOption.Gb18030)
        {
            Encoding gb = Encoding.GetEncoding("GB18030", EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("\uFFFD"));
            string text = gb.GetString(cleanBytes);
            return (StripLeadingBomChar(text), "GB18030", cleanedNulls);
        }

        if (option == TxtEncodingOption.ShiftJis)
        {
            Encoding sjis = Encoding.GetEncoding(932, EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("\uFFFD"));
            string text = sjis.GetString(cleanBytes);
            return (StripLeadingBomChar(text), "Shift-JIS", cleanedNulls);
        }

        // Auto detection order: UTF-8 BOM -> strict UTF-8 -> GB18030 vs Shift-JIS
        if (hasUtf8Bom)
        {
            try
            {
                string text = StrictUtf8.GetString(cleanBytes, bomOffset, cleanBytes.Length - bomOffset);
                return (StripLeadingBomChar(text), "UTF-8 (BOM)", cleanedNulls);
            }
            catch (DecoderFallbackException)
            {
                // Fall through if BOM was misleading
            }
        }

        try
        {
            string utf8Text = StrictUtf8.GetString(cleanBytes, bomOffset, cleanBytes.Length - bomOffset);
            return (StripLeadingBomChar(utf8Text), hasUtf8Bom ? "UTF-8 (BOM)" : "UTF-8", cleanedNulls);
        }
        catch (DecoderFallbackException)
        {
            // Not valid UTF-8: disambiguate GB18030 vs Shift-JIS
        }

        Encoding strictGb = Encoding.GetEncoding("GB18030", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        Encoding strictSjis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

        string? gbDecoded = null;
        string? sjisDecoded = null;
        try { gbDecoded = strictGb.GetString(cleanBytes); } catch (DecoderFallbackException) { }
        try { sjisDecoded = strictSjis.GetString(cleanBytes); } catch (DecoderFallbackException) { }

        if (gbDecoded != null && sjisDecoded != null)
        {
            double gbScore = ScoreDecodedText(gbDecoded, isShiftJis: false);
            double sjisScore = ScoreDecodedText(sjisDecoded, isShiftJis: true);
            return sjisScore > gbScore
                ? (StripLeadingBomChar(sjisDecoded), "Shift-JIS", cleanedNulls)
                : (StripLeadingBomChar(gbDecoded), "GB18030", cleanedNulls);
        }

        if (gbDecoded != null)
            return (StripLeadingBomChar(gbDecoded), "GB18030", cleanedNulls);
        if (sjisDecoded != null)
            return (StripLeadingBomChar(sjisDecoded), "Shift-JIS", cleanedNulls);

        // Final lenient fallback to GB18030
        Encoding lenientGb = Encoding.GetEncoding("GB18030", EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("\uFFFD"));
        return (StripLeadingBomChar(lenientGb.GetString(cleanBytes)), "GB18030", cleanedNulls);
    }

    private static (byte[] CleanBytes, int NullCount) RejectBinaryAndStripNulls(byte[] bytes)
    {
        int nullCount = 0;
        int controlCount = 0;

        for (int i = 0; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            if (b == 0x00)
            {
                nullCount++;
            }
            else if (b < 0x20 && b is not (0x09 or 0x0A or 0x0C or 0x0D))
            {
                controlCount++;
            }
        }

        double nullRatio = (double)nullCount / bytes.Length;
        double controlRatio = (double)controlCount / bytes.Length;

        bool tooManyNulls = nullCount == bytes.Length || (bytes.Length >= 8 && nullRatio > 0.15);
        bool tooManyControls = controlRatio > 0.02 && (controlCount >= 2 || bytes.Length < 64);
        if (tooManyNulls || tooManyControls)
            throw new InvalidDataException(Localization.T("Txt.BinaryRejected"));

        if (nullCount == 0)
            return (bytes, 0);

        byte[] clean = new byte[bytes.Length - nullCount];
        int dst = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] != 0x00) clean[dst++] = bytes[i];
        }
        return (clean, nullCount);
    }

    private static (string Text, string EncodingName, int CleanedNulls) CleanAndValidateDecodedUtf16(string raw, string encodingName)
    {
        if (raw.Length == 0)
            return ("", encodingName, 0);

        int nullChars = 0;
        int controlChars = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '\0') nullChars++;
            else if (c < 0x20 && c is not ('\t' or '\n' or '\f' or '\r')) controlChars++;
        }

        double nullRatio = (double)nullChars / raw.Length;
        double controlRatio = (double)controlChars / raw.Length;
        if (nullChars == raw.Length || (raw.Length >= 8 && nullRatio > 0.15) || (controlRatio > 0.02 && controlChars >= 2))
            throw new InvalidDataException(Localization.T("Txt.BinaryRejected"));

        if (nullChars == 0)
            return (StripLeadingBomChar(raw), encodingName, 0);

        var sb = new StringBuilder(raw.Length - nullChars);
        for (int i = 0; i < raw.Length; i++)
        {
            if (raw[i] != '\0') sb.Append(raw[i]);
        }
        return (StripLeadingBomChar(sb.ToString()), encodingName, nullChars);
    }

    private static bool TryDetectBomlessUtf16(byte[] bytes, out string text, out string encodingName, out int cleanedNulls)
    {
        text = "";
        encodingName = "";
        cleanedNulls = 0;

        if (bytes.Length < 4 || (bytes.Length & 1) != 0)
            return false;

        int pairs = bytes.Length / 2;
        int evenZeros = 0;
        int oddZeros = 0;
        int bothZeros = 0;
        int samplePairs = Math.Min(pairs, 4096);
        for (int i = 0; i < samplePairs; i++)
        {
            byte lo = bytes[i * 2];
            byte hi = bytes[i * 2 + 1];
            if (lo == 0 && hi == 0) bothZeros++;
            else if (hi == 0 && lo >= 0x09 && lo < 0x80) oddZeros++;
            else if (lo == 0 && hi >= 0x09 && hi < 0x80) evenZeros++;
        }

        if ((double)bothZeros / samplePairs > 0.05)
            return false;

        bool looksLe = (double)oddZeros / samplePairs >= 0.20 && evenZeros <= oddZeros / 4;
        bool looksBe = (double)evenZeros / samplePairs >= 0.20 && oddZeros <= evenZeros / 4;
        if (!looksLe && !looksBe)
            return false;

        try
        {
            string decoded = (looksBe ? StrictUtf16Be : StrictUtf16Le).GetString(bytes);
            (text, encodingName, cleanedNulls) = CleanAndValidateDecodedUtf16(decoded, looksBe ? "UTF-16 BE" : "UTF-16 LE");
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool LooksLikeBigEndianUtf16(byte[] bytes)
    {
        int pairs = Math.Min(bytes.Length / 2, 2048);
        int evenZeros = 0, oddZeros = 0;
        for (int i = 0; i < pairs; i++)
        {
            if (bytes[i * 2] == 0 && bytes[i * 2 + 1] != 0) evenZeros++;
            else if (bytes[i * 2 + 1] == 0 && bytes[i * 2] != 0) oddZeros++;
        }
        return evenZeros > oddZeros * 2;
    }

    private static double ScoreDecodedText(string text, bool isShiftJis)
    {
        double score = 0;
        int sample = Math.Min(text.Length, 8000);
        for (int i = 0; i < sample; i++)
        {
            char c = text[i];
            if (c is >= '\u3040' and <= '\u30FF') // Hiragana & Katakana
            {
                score += isShiftJis ? 6.0 : 1.0;
            }
            else if (c is >= '\uFF61' and <= '\uFF9F') // Half-width Katakana (strong GBK-as-SJIS mojibake signal)
            {
                score -= isShiftJis ? 8.0 : 2.0;
            }
            else if (c is >= '\uE000' and <= '\uF8FF' || c == '\uFFFD' || (c >= '\u0080' && c <= '\u009F'))
            {
                score -= 10.0;
            }
            else if (c is '。' or '，' or '、' or '！' or '？' or '「' or '」' or '“' or '”' or '《' or '》' or '：')
            {
                score += 2.5;
            }
            else if (CommonChineseChars.Contains(c))
            {
                score += isShiftJis ? 1.5 : 3.0;
            }
            else if (c is >= '\u4E00' and <= '\u9FFF')
            {
                score += 0.2;
            }
        }
        return score;
    }

    private static string StripLeadingBomChar(string text) =>
        text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
}
