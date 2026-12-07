namespace Novelsoul;

/// <summary>
/// Character data reuses the knowledge-base cards, so a character keeps its stable card id and any
/// existing fields, sources and references. Nothing is copied into a second store.
/// </summary>
public static class RoleFields
{
    public const string Alias = "alias";
    public const string Summary = "summary";
    public const string Appearance = "appearance";
    public const string Personality = "personality";
    public const string History = "history";

    public static readonly (string Key, string Name, KbFieldKind Kind)[] Base =
    {
        (Alias, "别名", KbFieldKind.SingleLine),
        (Summary, "简介", KbFieldKind.Multiline),
        (Appearance, "外貌", KbFieldKind.Multiline),
        (Personality, "性格", KbFieldKind.Multiline),
        (History, "经历备注", KbFieldKind.Multiline)
    };
}

/// <summary>One filled-in character attribute, already formatted for reading.</summary>
public sealed record CharacterAttribute(KbField Field, string Text, bool IsNumber, bool Editable = true);

/// <summary>One directed relation row, always "source's [name] is target".</summary>
public sealed record CharacterRelation(
    Guid FieldId, string Name, Guid TargetId, string TargetName,
    RelationCategory Category = RelationCategory.Neutral,
    RelationStrength Strength = RelationStrength.Medium,
    string Note = "");

public enum RelationAddResult { Added, Duplicate, InvalidName, NameConflict, LimitReached, WrongType }

/// <summary>
/// Rules for character categories, characters, free attributes and directed relations.
/// All display text is author content; only ids and the stable role keys carry meaning.
/// </summary>
public static class CharacterModel
{
    /// <summary>Names written by earlier builds. They are a read-only fallback, never the identity.</summary>
    public static readonly string[] LegacyTypeNames = { "角色", "人物", "登场人物" };

    public static List<KbType> MarkedTypes(KnowledgeBase? knowledge) =>
        knowledge?.Types.Where(type => type.IsCharacter).ToList() ?? new List<KbType>();

    public static bool HasMarkers(KnowledgeBase? knowledge) =>
        knowledge?.Types.Any(type => type.IsCharacter) == true;

    /// <summary>Every category that is not marked as a character category yet; the mapping picker
    /// offers these so a renamed or custom category can be chosen explicitly.</summary>
    public static List<KbType> Candidates(KnowledgeBase? knowledge) =>
        knowledge?.Types.Where(type => !type.IsCharacter).ToList() ?? new List<KbType>();

    /// <summary>Old category names, used only as a read-only fallback while no marker exists.</summary>
    public static List<KbType> LegacyCandidates(KnowledgeBase? knowledge) =>
        Candidates(knowledge).Where(type => IsLegacyName(type.Name)).ToList();
    public static bool IsLegacyName(string? name) =>
        name != null && LegacyTypeNames.Contains(name.Trim(), StringComparer.Ordinal);

    /// <summary>
    /// Types treated as character categories right now. A stable marker always wins; the old
    /// Chinese type name is only used while no type carries a marker.
    /// </summary>
    public static List<KbType> RoleTypes(KnowledgeBase? knowledge)
    {
        List<KbType> marked = MarkedTypes(knowledge);
        return marked.Count > 0 ? marked : LegacyCandidates(knowledge);
    }

    /// <summary>
    /// True when the book has knowledge categories but none of them is marked as a character
    /// category yet. Any book type can be picked, so a renamed legacy category is still offered
    /// even though its Chinese name no longer matches.
    /// </summary>
    public static bool NeedsMapping(KnowledgeBase? knowledge) =>
        !HasMarkers(knowledge) && knowledge?.Types.Count > 0 &&
        LegacyCandidates(knowledge).Count != 1;

    public static bool IsRoleType(KbType? type) => type?.IsCharacter == true;

    public static bool IsCharacter(Book book, KbCard card) => IsCharacter(book.Knowledge, card);

    public static bool IsCharacter(KnowledgeBase? knowledge, KbCard card)
    {
        if (knowledge?.FindType(card.TypeId) is not { } type) return false;
        return RoleTypes(knowledge).Any(candidate => candidate.Id == type.Id);
    }

    public static List<KbCard> Characters(Book book) => Characters(book.Knowledge);

    public static List<KbCard> Characters(KnowledgeBase? knowledge)
    {
        if (knowledge == null) return new List<KbCard>();
        HashSet<Guid> roleIds = RoleTypes(knowledge).Select(type => type.Id).ToHashSet();
        return knowledge.Cards
            .Where(card => roleIds.Contains(card.TypeId))
            .OrderBy(card => card.Title, StringComparer.CurrentCulture)
            .ToList();
    }

    public static KbType EnsureRoleType(Book book)
    {
        KnowledgeBase knowledge = book.EnsureKnowledge();
        List<KbType> roles = RoleTypes(knowledge);
        if (roles.Count > 0)
        {
            // The first time a character is actually created the chosen category gets the stable
            // marker, so a later rename or a language switch cannot make the characters vanish.
            // Browsing alone never reaches this method, so nothing is written just by looking.
            foreach (KbType role in roles)
            {
                if (!role.IsCharacter)
                {
                    role.IsCharacter = true;
                    break;
                }
            }
            return roles[0];
        }
        // Exactly one legacy-looking category: adopt its id instead of creating a second truth.
        List<KbType> candidates = LegacyCandidates(knowledge);
        if (candidates.Count == 1)
        {
            candidates[0].IsCharacter = true;
            return candidates[0];
        }
        var type = new KbType { Name = "角色", IsCharacter = true };
        foreach ((string key, string name, KbFieldKind kind) in RoleFields.Base)
            type.Fields.Add(new KbField { Name = name, Kind = kind, RoleKey = key });
        knowledge.Types.Add(type);
        return type;
    }

    /// <summary>
    /// Returns the field that carries a fixed base slot, adopting a same-named field written by an
    /// older build instead of adding a second one with the same name. The existing field keeps its
    /// id, values and kind; only the stable role key is attached.
    /// </summary>
    public static KbField EnsureBaseField(KbType type, string roleKey, string name, KbFieldKind kind)
    {
        KbField? byKey = type.Fields.FirstOrDefault(field => field.RoleKey == roleKey);
        if (byKey != null) return byKey;
        KbField? byName = type.Fields.FirstOrDefault(field =>
            field.RoleKey == null && string.Equals(field.Name, name, StringComparison.Ordinal));
        if (byName != null)
        {
            byName.RoleKey = roleKey;
            return byName;
        }
        var created = new KbField { Name = name, Kind = kind, RoleKey = roleKey };
        type.Fields.Add(created);
        return created;
    }

    /// <summary>Persists the author's one-time mapping of existing categories to characters.</summary>
    public static void Map(Book book, IEnumerable<Guid> typeIds)
    {
        KnowledgeBase knowledge = book.EnsureKnowledge();
        foreach (Guid id in typeIds)
        {
            if (knowledge.FindType(id) is { } type) type.IsCharacter = true;
        }
    }

    public static KbCard Create(Book book, string name, KbType? type = null)
    {
        KnowledgeBase knowledge = book.EnsureKnowledge();
        type ??= EnsureRoleType(book);
        var card = new KbCard { TypeId = type.Id, Title = (name ?? "").Trim() };
        knowledge.Cards.Add(card);
        return card;
    }

    public static bool AddSource(KbCard card, Entry entry, string excerpt, int? startOffset = null, int? length = null)
    {
        string text = excerpt ?? "";
        bool duplicate = card.Sources.Any(existing =>
            existing.EntryId == entry.Id &&
            string.Equals(existing.Text, text, StringComparison.Ordinal) &&
            existing.StartOffset == startOffset &&
            existing.Length == length);
        if (duplicate) return false;
        card.Sources.Add(new KbSource
        {
            EntryId = entry.Id,
            Kind = entry.Kind,
            Title = entry.Title,
            Text = text,
            StartOffset = startOffset,
            Length = length
        });
        return true;
    }

    public static List<(KbCard Card, KbSource Source)> SourcesForEntry(Book book, Guid entryId)
    {
        var results = new List<(KbCard Card, KbSource Source)>();
        foreach (KbCard card in Characters(book))
        {
            foreach (KbSource source in card.Sources)
            {
                if (source.EntryId == entryId) results.Add((card, source));
            }
        }
        return results;
    }

    public static string? DeleteProblem(Book book, Guid id)
    {
        if (book.Knowledge?.FindCard(id) is not { } card)
            return Localization.T("Char.DeletedElsewhere");
        return KnowledgeRules.CardDeleteBlock(book.Knowledge, card) ?? MapRules.CardDeleteBlock(book, card);
    }

    /// <summary>Both deletion entrances operate on the latest book, and roll back failed saves.</summary>
    public static bool TryDelete(Book book, Guid id, Func<string?>? save, out string? error)
    {
        error = DeleteProblem(book, id);
        if (error != null) return false;
        KnowledgeBase live = book.Knowledge!;
        KnowledgeBase previous = live.Clone();
        live.Cards.Remove(live.FindCard(id)!);
        try { error = save?.Invoke(); }
        catch (Exception ex) { error = ex.Message; }
        if (error != null) { book.Knowledge = previous; return false; }
        RelationsChanged?.Invoke(live);
        return true;
    }

    /// <summary>A stable fingerprint of one card, used to notice a stale editor.</summary>
    public static string Signature(KbCard card)
    {
        var text = new System.Text.StringBuilder();
        text.Append(card.Title).Append('\u001f').Append(card.Notes)
            .Append('\u001f').Append(GetFaction(card))
            .Append('\u001f').Append(string.Join(",", GetTags(card)))
            .Append('\u001f');
        foreach (KbValue value in card.Values.OrderBy(value => value.FieldId))
        {
            text.Append(value.FieldId.ToString("N")).Append(':')
                .Append(value.Text).Append(':')
                .Append(value.Number?.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(':')
                .Append(value.Flag).Append(':')
                .Append(value.OptionId).Append(':')
                .Append(value.References == null ? "" : string.Join(",", value.References)).Append(':');
            if (value.RelationMeta is { Count: > 0 } metaMap)
            {
                foreach (KeyValuePair<Guid, KbRelationMeta> pair in metaMap.OrderBy(entry => entry.Key))
                {
                    text.Append(pair.Key.ToString("N")).Append('=')
                        .Append((int)pair.Value.Category).Append('/')
                        .Append((int)pair.Value.EffectiveStrength).Append('/')
                        .Append((pair.Value.Note ?? "").Trim()).Append(';');
                }
            }
            text.Append('\u001e');
        }
        foreach (KbSource source in card.Sources)
        {
            text.Append(source.EntryId).Append(':').Append(source.Kind).Append(':')
                .Append(source.Title).Append(':').Append(source.Text).Append(':')
                .Append(source.StartOffset).Append(':').Append(source.Length).Append('\u001e');
        }
        return text.ToString();
    }

    /// <summary>Result of merging one editor draft into the live knowledge base.</summary>
    public enum MergeOutcome
    {
        Saved,
        Missing,
        Stale,
        FieldConflict
    }

    /// <summary>
    /// Writes one edited card back into the live knowledge base without replacing it wholesale.
    /// Type-level fields added by the editor are appended; when a same-named field already exists
    /// (for example one written by an older build), its id is kept and the edited value is moved
    /// onto it. Other cards, their fields and their sources are left untouched, so a second editor
    /// opened from the graph can never be overwritten by the first one's stale snapshot.
    ///
    /// Two editors for the same card are a real race: the outer window holds a snapshot taken
    /// before the inner one saved. Rather than overwriting, the merge reports
    /// <see cref="MergeOutcome.Stale"/> when the live card no longer matches the baseline the
    /// editor opened with and <see cref="MergeOutcome.Missing"/> when the card was deleted
    /// meanwhile (a stale editor must never resurrect it). The caller keeps its draft, so nothing
    /// the author typed is lost.
    /// </summary>
    public static MergeOutcome MergeCard(KnowledgeBase live, KnowledgeBase draft, KbCard edited,
        string? baseline, out string? problem)
    {
        problem = null;
        KbCard? liveCard = live.FindCard(edited.Id);
        if (liveCard == null)
        {
            problem = "missing";
            return MergeOutcome.Missing;
        }
        if (baseline != null && !string.Equals(Signature(liveCard), baseline, StringComparison.Ordinal))
        {
            problem = "stale";
            return MergeOutcome.Stale;
        }

        KbType? draftType = draft.FindType(edited.TypeId);
        KbType? liveType = live.FindType(edited.TypeId);
        if (draftType != null && liveType == null)
        {
            liveType = draftType.Clone();
            live.Types.Add(liveType);
        }
        if (liveType == null || draftType == null) return MergeOutcome.Saved;

        var moved = new Dictionary<Guid, Guid>();
        foreach (KbField field in draftType.Fields)
        {
            KbField? sameId = liveType.Fields.FirstOrDefault(candidate => candidate.Id == field.Id);
            if (sameId != null)
            {
                if (sameId.RoleKey == null && field.RoleKey != null) sameId.RoleKey = field.RoleKey;
                continue;
            }
            KbField? sameName = liveType.Fields.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, field.Name, StringComparison.Ordinal));
            if (sameName != null)
            {
                // Only adopt a same-named field when it means the same thing. A field that differs
                // in kind, unit or target type is a different fact that happens to share a name.
                bool compatible = sameName.Kind == field.Kind &&
                    string.Equals(sameName.Unit, field.Unit, StringComparison.Ordinal) &&
                    sameName.TargetTypeId == field.TargetTypeId &&
                    sameName.Multiple == field.Multiple;
                if (!compatible)
                {
                    problem = sameName.Name;
                    return MergeOutcome.FieldConflict;
                }
                moved[field.Id] = sameName.Id;
                if (sameName.RoleKey == null && field.RoleKey != null) sameName.RoleKey = field.RoleKey;
                continue;
            }
            liveType.Fields.Add(field.Clone());
        }

        liveCard.Title = edited.Title;
        liveCard.Notes = edited.Notes;
        liveCard.Faction = string.IsNullOrWhiteSpace(edited.Faction) ? null : edited.Faction.Trim();
        liveCard.Tags = edited.Tags == null ? null : NormalizeTags(edited.Tags);
        liveCard.Values.Clear();
        foreach (KbValue value in edited.Values)
        {
            KbValue copy = value.Clone();
            if (moved.TryGetValue(copy.FieldId, out Guid target)) copy.FieldId = target;
            liveCard.Values.Add(copy);
        }
        liveCard.Sources.Clear();
        liveCard.Sources.AddRange(edited.Sources.Select(source => source.Clone()));
        return MergeOutcome.Saved;
    }

    public static KbField? RoleField(KnowledgeBase? knowledge, KbCard card, string roleKey)
    {
        if (knowledge?.FindType(card.TypeId) is not { } type) return null;
        return type.Fields.FirstOrDefault(field => field.RoleKey == roleKey);
    }

    public static string ReadText(KbCard card, KbField? field)
    {
        if (field == null) return "";
        KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
        if (value == null) return "";
        if (field.Kind == KbFieldKind.Number && value.Number is { } number)
            return number.ToString("0.############################", System.Globalization.CultureInfo.CurrentCulture);
        return value.Text ?? "";
    }

    public static void WriteText(KbCard card, KbField field, string? text)
    {
        KbValue value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id)
            ?? AddValue(card, field.Id);
        string raw = text ?? "";
        if (field.Kind == KbFieldKind.Number)
        {
            value.Text = raw;
            value.Number = decimal.TryParse(raw.Trim(), System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out decimal number) ? number : null;
            return;
        }
        value.Text = raw;
    }

    /// <summary>Read-only rendering of any stored value, used by the archive window.</summary>
    public static string DescribeValue(KnowledgeBase knowledge, KbField field, KbValue value)
    {
        switch (field.Kind)
        {
            case KbFieldKind.Number:
                if (value.Number is not { } number) return "";
                string text = number.ToString("0.############################", System.Globalization.CultureInfo.CurrentCulture);
                return string.IsNullOrWhiteSpace(field.Unit) ? text : text + " " + field.Unit;
            case KbFieldKind.Boolean:
                return value.Flag == true ? "✓" : "";
            case KbFieldKind.Choice:
                return field.Options.FirstOrDefault(option => option.Id == value.OptionId)?.Label ?? "";
            case KbFieldKind.Reference:
                if (value.References is not { Count: > 0 } references) return "";
                return string.Join("、", references
                    .Select(id => knowledge.FindCard(id)?.Title)
                    .Where(title => !string.IsNullOrWhiteSpace(title)));
            default:
                return value.Text ?? "";
        }
    }

    private static KbValue AddValue(KbCard card, Guid fieldId)
    {
        var value = new KbValue { FieldId = fieldId };
        card.Values.Add(value);
        return value;
    }

    /// <summary>Base fields in fixed order, skipping the ones the author never filled in.</summary>
    public static List<CharacterAttribute> BaseAttributes(KnowledgeBase? knowledge, KbCard card)
    {
        var rows = new List<CharacterAttribute>();
        foreach ((string key, _, _) in RoleFields.Base)
        {
            KbField? field = RoleField(knowledge, card, key);
            if (field == null) continue;
            string text = ReadText(card, field);
            if (string.IsNullOrWhiteSpace(text)) continue;
            rows.Add(new CharacterAttribute(field, text, field.Kind == KbFieldKind.Number));
        }
        return rows;
    }

    /// <summary>
    /// Every filled-in field that is not one of the fixed base fields, including fields created by
    /// older builds that this simplified form never showed. All are preserved, not rebuilt.
    /// Text and number attributes stay editable in the simple form; choice, flag and reference
    /// attributes are shown read-only so their existing meaning is never rewritten by hand.
    /// </summary>
    public static List<CharacterAttribute> Attributes(KnowledgeBase? knowledge, KbCard card)
    {
        if (knowledge?.FindType(card.TypeId) is not { } type) return new List<CharacterAttribute>();
        var rows = new List<CharacterAttribute>();
        foreach (KbField field in type.Fields)
        {
            if (field.RoleKey != null) continue;
            if (field.Kind is KbFieldKind.Choice or KbFieldKind.Boolean or KbFieldKind.Reference)
            {
                KbValue? stored = card.Values.FirstOrDefault(value => value.FieldId == field.Id);
                if (stored == null) continue;
                string rendered = DescribeValue(knowledge, field, stored);
                if (string.IsNullOrWhiteSpace(rendered)) continue;
                rows.Add(new CharacterAttribute(field, rendered, false, Editable: false));
                continue;
            }
            string text = ReadText(card, field);
            if (string.IsNullOrWhiteSpace(text)) continue;
            string shown = field.Kind == KbFieldKind.Number && !string.IsNullOrWhiteSpace(field.Unit)
                ? text + " " + field.Unit
                : text;
            rows.Add(new CharacterAttribute(field, shown, field.Kind == KbFieldKind.Number));
        }
        return rows;
    }

    public static KbField EnsureAttribute(KbType type, string name, KbFieldKind kind, string unit = "")
    {
        string trimmed = (name ?? "").Trim();
        KbField? existing = type.Fields.FirstOrDefault(field =>
            field.RoleKey == null && string.Equals(field.Name, trimmed, StringComparison.Ordinal));
        if (existing != null) return existing;
        var field = new KbField { Name = trimmed, Kind = kind, Unit = (unit ?? "").Trim() };
        if (kind == KbFieldKind.Number) field.Decimals = 2;
        type.Fields.Add(field);
        return field;
    }

    // ------------------------------------------------------------------ faction & tags

    public const string UnassignedFactionSentinel = "\u0000__unassigned__";

    private static readonly (byte R, byte G, byte B) NeutralFactionRgb = (0x76, 0x82, 0x90);

    private static readonly (byte R, byte G, byte B)[] FactionPalette =
    {
        (0x31, 0x5A, 0x42),
        (0x3B, 0x6B, 0x93),
        (0x99, 0x56, 0x35),
        (0x6C, 0x4D, 0x8C),
        (0x2D, 0x7A, 0x73),
        (0x96, 0x43, 0x5B),
        (0x88, 0x6A, 0x26),
        (0x4F, 0x5D, 0x95)
    };

    public static string GetFaction(KbCard? card) => card?.Faction?.Trim() ?? string.Empty;

    public static void SetFaction(KbCard card, string? faction)
    {
        string trimmed = (faction ?? string.Empty).Trim();
        card.Faction = trimmed.Length == 0 ? null : trimmed;
    }

    public static IReadOnlyList<string> GetTags(KbCard? card)
    {
        if (card?.Tags == null || card.Tags.Count == 0) return Array.Empty<string>();
        return card.Tags;
    }

    public static List<string> ParseTags(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new List<string>();
        return NormalizeTags(raw.Split(new[] { ',', '，', '、', ';', '；', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries)) ?? new List<string>();
    }

    private static List<string>? NormalizeTags(IEnumerable<string> items)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string item in items)
        {
            string cleaned = (item ?? string.Empty).Trim().TrimStart('#').Trim();
            if (cleaned.Length == 0) continue;
            if (seen.Add(cleaned)) result.Add(cleaned);
        }
        return result.Count == 0 ? null : result;
    }

    public static string FormatTags(KbCard? card) => string.Join("、", GetTags(card));

    public static void SetTags(KbCard card, IEnumerable<string>? tags)
    {
        card.Tags = tags == null ? null : NormalizeTags(tags);
    }

    public static void SetTagsFromText(KbCard card, string? raw)
    {
        List<string> parsed = ParseTags(raw);
        card.Tags = parsed.Count == 0 ? null : parsed;
    }

    public static List<string> AllFactions(KnowledgeBase? knowledge)
    {
        if (knowledge == null) return new List<string>();
        return Characters(knowledge)
            .Select(GetFaction)
            .Where(faction => faction.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(faction => faction, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static List<string> AllTags(KnowledgeBase? knowledge)
    {
        if (knowledge == null) return new List<string>();
        return Characters(knowledge)
            .SelectMany(GetTags)
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(tag => tag, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static bool MatchesFilter(KnowledgeBase? knowledge, KbCard card, string? query,
        string? faction = null, string? tag = null)
    {
        if (!string.IsNullOrEmpty(faction))
        {
            string cardFaction = GetFaction(card);
            if (string.Equals(faction, UnassignedFactionSentinel, StringComparison.Ordinal))
            {
                if (cardFaction.Length > 0) return false;
            }
            else if (!string.Equals(cardFaction, faction, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            if (!GetTags(card).Any(item => string.Equals(item, tag.Trim(), StringComparison.OrdinalIgnoreCase)))
                return false;
        }

        string trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0) return true;

        if (card.Title.Contains(trimmed, StringComparison.CurrentCultureIgnoreCase)) return true;
        if (GetFaction(card).Contains(trimmed, StringComparison.CurrentCultureIgnoreCase)) return true;
        if (GetTags(card).Any(item => item.Contains(trimmed, StringComparison.CurrentCultureIgnoreCase))) return true;
        if (RoleField(knowledge, card, RoleFields.Alias) is { } aliasField &&
            ReadText(card, aliasField).Contains(trimmed, StringComparison.CurrentCultureIgnoreCase))
            return true;
        if (RoleField(knowledge, card, RoleFields.Summary) is { } summaryField &&
            ReadText(card, summaryField).Contains(trimmed, StringComparison.CurrentCultureIgnoreCase))
            return true;
        return false;
    }

    public static (byte R, byte G, byte B) FactionRgb(string? faction)
    {
        string key = (faction ?? string.Empty).Trim().ToLowerInvariant();
        if (key.Length == 0) return NeutralFactionRgb;
        uint hash = 2166136261u;
        foreach (char ch in key)
        {
            hash ^= ch;
            hash *= 16777619u;
        }
        return FactionPalette[(int)(hash % (uint)FactionPalette.Length)];
    }

    // ------------------------------------------------------------------ relations

    public static KbRelationMeta? NormalizeMeta(RelationCategory category, RelationStrength strength, string? note)
    {
        string trimmedNote = (note ?? string.Empty).Trim();
        if (category == RelationCategory.Neutral &&
            strength == RelationStrength.Medium &&
            trimmedNote.Length == 0)
        {
            return null;
        }
        return new KbRelationMeta
        {
            Category = category,
            Strength = strength == RelationStrength.Medium ? null : strength,
            Note = trimmedNote.Length == 0 ? null : trimmedNote
        };
    }

    public static KbRelationMeta GetRelationMeta(KbCard source, Guid fieldId, Guid targetId)
    {
        KbValue? value = source.Values.FirstOrDefault(candidate => candidate.FieldId == fieldId);
        if (value?.RelationMeta != null && value.RelationMeta.TryGetValue(targetId, out KbRelationMeta? meta) && meta != null)
            return meta;
        return new KbRelationMeta();
    }

    public static void SetRelationMeta(KbCard source, Guid fieldId, Guid targetId, KbRelationMeta? meta)
    {
        KbValue? value = source.Values.FirstOrDefault(candidate => candidate.FieldId == fieldId);
        if (value == null) return;
        KbRelationMeta? normalized = meta == null
            ? null
            : NormalizeMeta(meta.Category, meta.EffectiveStrength, meta.Note);
        if (normalized == null)
        {
            if (value.RelationMeta != null)
            {
                value.RelationMeta.Remove(targetId);
                if (value.RelationMeta.Count == 0) value.RelationMeta = null;
            }
            return;
        }
        value.RelationMeta ??= new Dictionary<Guid, KbRelationMeta>();
        value.RelationMeta[targetId] = normalized;
    }

    public static (byte R, byte G, byte B) CategoryRgb(RelationCategory category) => category switch
    {
        RelationCategory.Friendly => (0x2E, 0x85, 0x55),
        RelationCategory.Faction => (0x3D, 0x6A, 0x99),
        RelationCategory.Hostile => (0xB8, 0x3B, 0x3B),
        _ => (0x8E, 0x99, 0xA6)
    };

    public static string CategoryLabel(RelationCategory category) => category switch
    {
        RelationCategory.Friendly => Localization.T("Char.RelCat.Friendly"),
        RelationCategory.Faction => Localization.T("Char.RelCat.Faction"),
        RelationCategory.Hostile => Localization.T("Char.RelCat.Hostile"),
        _ => Localization.T("Char.RelCat.Neutral")
    };

    public static string StrengthLabel(RelationStrength strength) => strength switch
    {
        RelationStrength.Light => Localization.T("Char.RelStr.Light"),
        RelationStrength.Deep => Localization.T("Char.RelStr.Deep"),
        _ => Localization.T("Char.RelStr.Medium")
    };

    public static List<CharacterRelation> Outgoing(Book book, KbCard card)
    {
        var rows = new List<CharacterRelation>();
        if (book.Knowledge?.FindType(card.TypeId) is not { } type) return rows;
        HashSet<Guid> roles = Characters(book).Select(character => character.Id).ToHashSet();
        foreach (KbField field in type.Fields.Where(field => field.Kind == KbFieldKind.Reference))
        {
            KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
            if (value?.References == null) continue;
            foreach (Guid target in value.References.Distinct())
            {
                if (!roles.Contains(target)) continue; // equipment/place references stay out of the graph
                KbCard? other = book.Knowledge.FindCard(target);
                if (other == null) continue;
                KbRelationMeta meta = GetRelationMeta(card, field.Id, other.Id);
                rows.Add(new CharacterRelation(field.Id, field.Name, other.Id, other.Title,
                    meta.Category, meta.EffectiveStrength, meta.Note ?? string.Empty));
            }
        }
        return rows;
    }

    public static List<CharacterRelation> Incoming(Book book, KbCard card)
    {
        var rows = new List<CharacterRelation>();
        foreach (KbCard source in Characters(book))
        {
            if (source.Id == card.Id) continue;
            if (book.Knowledge?.FindType(source.TypeId) is not { } type) continue;
            foreach (KbField field in type.Fields.Where(field => field.Kind == KbFieldKind.Reference))
            {
                KbValue? value = source.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
                if (value?.References?.Contains(card.Id) != true) continue;
                KbRelationMeta meta = GetRelationMeta(source, field.Id, card.Id);
                rows.Add(new CharacterRelation(field.Id, field.Name, source.Id, source.Title,
                    meta.Category, meta.EffectiveStrength, meta.Note ?? string.Empty));
            }
        }
        return rows;
    }

    /// <summary>
    /// Adds "source's [name] is target". The relation name becomes a Reference field on the source
    /// card's type; the value holds one target, so the direction is stored, never inferred.
    /// Fields created by an older build are reused only when they can hold this relation: a single
    /// value field that already points somewhere else, or a field limited to another target type,
    /// is reported instead of being silently overfilled.
    /// </summary>
    /// <summary>
    /// Raised after a relation changed, with the knowledge base that changed. A graph window only
    /// reacts when the event belongs to its own book, so two open books never refresh each other.
    /// </summary>
    public static event Action<KnowledgeBase>? RelationsChanged;

    public static RelationAddResult AddRelation(KnowledgeBase knowledge, KbCard source, KbCard target, string name) =>
        AddRelation(knowledge, source, target, name, null);

    public static RelationAddResult AddRelation(
        KnowledgeBase knowledge, KbCard source, KbCard target, string name, KbRelationMeta? meta)
    {
        RelationAddResult check = CheckRelation(knowledge, source, target, name);
        if (check != RelationAddResult.Added) return check;
        if (knowledge.FindType(source.TypeId) is not { } type) return RelationAddResult.InvalidName;
        string trimmed = (name ?? "").Trim();
        KbField? field = type.Fields.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, trimmed, StringComparison.Ordinal));
        if (field == null)
        {
            field = new KbField
            {
                Name = trimmed,
                Kind = KbFieldKind.Reference,
                Multiple = true,
                AnyTarget = true, // role categories may differ; a null target type keeps cross-category links valid
                TargetTypeId = null
            };
            type.Fields.Add(field);
        }
        KbValue value = source.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id)
            ?? AddValue(source, field.Id);
        value.References ??= new List<Guid>();
        value.References.Add(target.Id);
        SetRelationMeta(source, field.Id, target.Id, meta);
        RelationsChanged?.Invoke(knowledge);
        return RelationAddResult.Added;
    }

    /// <summary>Validates a relation without touching the draft, so the UI can ask first.</summary>
    public static RelationAddResult CheckRelation(KnowledgeBase knowledge, KbCard source, KbCard target, string name)
    {
        string trimmed = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 40) return RelationAddResult.InvalidName;
        if (knowledge.FindType(source.TypeId) is not { } type) return RelationAddResult.InvalidName;
        KbField? field = type.Fields.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, trimmed, StringComparison.Ordinal));
        if (field == null) return RelationAddResult.Added;
        if (field.Kind != KbFieldKind.Reference) return RelationAddResult.NameConflict;
        if (field.TargetTypeId is { } expected && target.TypeId != expected) return RelationAddResult.WrongType;
        KbValue? value = source.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
        List<Guid> references = value?.References ?? new List<Guid>();
        if (references.Contains(target.Id)) return RelationAddResult.Duplicate;
        if (!field.Multiple && references.Count > 0) return RelationAddResult.LimitReached;
        return RelationAddResult.Added;
    }

    /// <summary>
    /// Replaces one stored relation in a single step: "source's [field] was oldTarget, now target
    /// under name". The check runs against the state the relation will have *after* the
    /// replacement, so changing a single-valued field from one character to another is a valid
    /// edit instead of a spurious "already filled" error. Nothing is mutated until the check
    /// passes, so a rejected edit leaves the old relation exactly as it was.
    /// </summary>
    public static RelationAddResult SetRelation(
        KnowledgeBase knowledge, KbCard source, Guid fieldId, Guid oldTarget, KbCard target, string name) =>
        SetRelation(knowledge, source, fieldId, oldTarget, target, name,
            GetRelationMeta(source, fieldId, oldTarget));

    public static RelationAddResult SetRelation(
        KnowledgeBase knowledge, KbCard source, Guid fieldId, Guid oldTarget, KbCard target, string name,
        KbRelationMeta? meta)
    {
        string trimmed = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 40) return RelationAddResult.InvalidName;
        if (knowledge.FindType(source.TypeId) is not { } type) return RelationAddResult.InvalidName;
        KbField? oldField = type.Fields.FirstOrDefault(field => field.Id == fieldId);
        if (oldField == null || oldField.Kind != KbFieldKind.Reference) return RelationAddResult.InvalidName;

        KbField? destination = string.Equals(trimmed, oldField.Name, StringComparison.Ordinal)
            ? oldField
            : type.Fields.FirstOrDefault(field => string.Equals(field.Name, trimmed, StringComparison.Ordinal));
        if (destination != null)
        {
            if (destination.Kind != KbFieldKind.Reference) return RelationAddResult.NameConflict;
            if (destination.TargetTypeId is { } expected && target.TypeId != expected) return RelationAddResult.WrongType;
            List<Guid> remaining = (source.Values
                    .FirstOrDefault(value => value.FieldId == destination.Id)?.References ?? new List<Guid>())
                  .Where(id => destination.Id != fieldId || id != oldTarget)
                .ToList();
            if (remaining.Contains(target.Id)) return RelationAddResult.Duplicate;
            if (!destination.Multiple && remaining.Count > 0) return RelationAddResult.LimitReached;
        }

        // Checked; now commit once.
        KbValue? oldValue = source.Values.FirstOrDefault(value => value.FieldId == fieldId);
        oldValue?.References?.Remove(oldTarget);
        SetRelationMeta(source, fieldId, oldTarget, null);
        if (destination == null)
        {
            destination = new KbField
            {
                Name = trimmed,
                Kind = KbFieldKind.Reference,
                Multiple = true,
                AnyTarget = true
            };
            type.Fields.Add(destination);
        }
        KbValue value = source.Values.FirstOrDefault(candidate => candidate.FieldId == destination.Id)
            ?? AddValue(source, destination.Id);
        value.References ??= new List<Guid>();
        if (!value.References.Contains(target.Id)) value.References.Add(target.Id);
        SetRelationMeta(source, destination.Id, target.Id, meta);
        RelationsChanged?.Invoke(knowledge);
        return RelationAddResult.Added;
    }

    public static bool RemoveRelation(KbCard source, Guid fieldId, Guid targetId) =>
        RemoveRelation(null, source, fieldId, targetId);

    public static bool RemoveRelation(KnowledgeBase? knowledge, KbCard source, Guid fieldId, Guid targetId)
    {
        KbValue? value = source.Values.FirstOrDefault(candidate => candidate.FieldId == fieldId);
        if (value?.References == null) return false;
        bool removed = value.References.Remove(targetId);
        SetRelationMeta(source, fieldId, targetId, null);
        if (removed && knowledge != null) RelationsChanged?.Invoke(knowledge);
        return removed;
    }

    /// <summary>Renames one stored relation by moving the target to a field with the new name.</summary>
    public static RelationAddResult RenameRelation(
        KnowledgeBase knowledge, KbCard source, KbCard target, Guid fieldId, string name)
    {
        if (!RemoveRelation(source, fieldId, target.Id)) return RelationAddResult.InvalidName;
        RelationAddResult result = AddRelation(knowledge, source, target, name);
        if (result is RelationAddResult.Added or RelationAddResult.Duplicate) return RelationAddResult.Added;
        return result;
    }

    /// <summary>Named relations already used in this book, most used first, for quick entry.</summary>
    public static List<string> CommonNames(KnowledgeBase? knowledge)
    {
        if (knowledge == null) return new List<string>();
        return knowledge.Types
            .SelectMany(type => type.Fields)
            .Where(field => field.Kind == KbFieldKind.Reference && field.RoleKey == null)
            .GroupBy(field => field.Name, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .Select(group => group.Key)
            .Take(8)
            .ToList();
    }
}
