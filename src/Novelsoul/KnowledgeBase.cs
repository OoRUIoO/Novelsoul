using System.Globalization;
using System.Text.Json.Serialization;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// The knowledge-base model is deliberately independent of WPF. It only holds IDs, field
/// definitions, cards, and values so a later SQLite store can reuse it unchanged.
/// Display names are never used as identity: every type, field, option, card, and reference
/// is addressed by a generated GUID.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum KbFieldKind { SingleLine, Multiline, Number, Boolean, Choice, Reference }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RelationCategory { Neutral = 0, Friendly = 1, Faction = 2, Hostile = 3 }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RelationStrength { Light = 0, Medium = 1, Deep = 2 }

public sealed class KbRelationMeta
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RelationCategory Category { get; set; } = RelationCategory.Neutral;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RelationStrength? Strength { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }

    [JsonIgnore]
    public RelationStrength EffectiveStrength => Strength ?? RelationStrength.Medium;

    [JsonIgnore]
    public bool IsDefault => Category == RelationCategory.Neutral &&
        EffectiveStrength == RelationStrength.Medium &&
        string.IsNullOrWhiteSpace(Note);

    public KbRelationMeta Clone() => new()
    {
        Category = Category,
        Strength = Strength,
        Note = Note
    };
}

public static class KbFieldKindLabels
{
    public static string Of(KbFieldKind kind) => kind switch
    {
        KbFieldKind.SingleLine => T("Kb.Kind.SingleLine"),
        KbFieldKind.Multiline => T("Kb.Kind.Multiline"),
        KbFieldKind.Number => T("Kb.Kind.Number"),
        KbFieldKind.Boolean => T("Kb.Kind.Boolean"),
        KbFieldKind.Choice => T("Kb.Kind.Choice"),
        KbFieldKind.Reference => T("Kb.Kind.Reference"),
        _ => kind.ToString()
    };
}

public sealed class KbOption
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public string Label { get; set; } = "";
    public override string ToString() => Label;
}

public sealed class KbField
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    [JsonRequired] public KbFieldKind Kind { get; set; }
    [JsonRequired] public bool Required { get; set; }
    public string Unit { get; set; } = "";
    public decimal? Min { get; set; }
    public decimal? Max { get; set; }
    public int? Decimals { get; set; }
    [JsonRequired] public List<KbOption> Options { get; set; } = new();
    public Guid? TargetTypeId { get; set; }
    public bool Multiple { get; set; }

    /// <summary>
    /// Reference fields used for character relations accept targets from any character category,
    /// so they carry no single target type. Ordinary reference fields keep a target type.
    /// </summary>
    public bool AnyTarget { get; set; }

    /// <summary>
    /// Stable marker for the built-in character fields (name, alias, summary, appearance,
    /// personality, history). Author-visible field names may change or be translated; this key
    /// must not. Null for ordinary user fields.
    /// </summary>
    public string? RoleKey { get; set; }

    public KbField Clone() => new()
    {
        Id = Id, Name = Name, Description = Description, Kind = Kind, Required = Required,
        Unit = Unit, Min = Min, Max = Max, Decimals = Decimals,
        Options = Options.Select(option => new KbOption { Id = option.Id, Label = option.Label }).ToList(),
        TargetTypeId = TargetTypeId, Multiple = Multiple, AnyTarget = AnyTarget, RoleKey = RoleKey
    };
}

public sealed class KbType
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    [JsonRequired] public List<KbField> Fields { get; set; } = new();

    /// <summary>
    /// Stable marker that this type is a character category. The type name is author content and may
    /// be renamed or translated, so character membership can never depend on it once marked.
    /// </summary>
    public bool IsCharacter { get; set; }

    public KbType Clone() => new()
    {
        Id = Id, Name = Name, Description = Description, IsCharacter = IsCharacter,
        Fields = Fields.Select(field => field.Clone()).ToList()
    };
    public override string ToString() => Name;
}

/// <summary>An immutable snapshot of a chapter or legacy text setting used as a card source.</summary>
public sealed class KbSource
{
    [JsonRequired] public Guid EntryId { get; set; }
    [JsonRequired] public string Kind { get; set; } = "";
    [JsonRequired] public string Title { get; set; } = "";
    [JsonRequired] public string Text { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StartOffset { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Length { get; set; }
    [JsonIgnore] public string Display => $"[{Kind}] {Title}";
    public KbSource Clone() => new()
    {
        EntryId = EntryId, Kind = Kind, Title = Title, Text = Text,
        StartOffset = StartOffset, Length = Length
    };
}

public sealed class KbValue
{
    [JsonRequired] public Guid FieldId { get; set; }
    /// <summary>Text, multiline, or the raw number input (kept so invalid input is never lost).</summary>
    public string? Text { get; set; }
    public decimal? Number { get; set; }
    public bool? Flag { get; set; }
    public Guid? OptionId { get; set; }
    public List<Guid>? References { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Guid, KbRelationMeta>? RelationMeta { get; set; }

    public KbValue Clone() => new()
    {
        FieldId = FieldId, Text = Text, Number = Number, Flag = Flag, OptionId = OptionId,
        References = References == null ? null : new List<Guid>(References),
        RelationMeta = RelationMeta == null ? null : RelationMeta.ToDictionary(pair => pair.Key, pair => pair.Value.Clone())
    };
}

public sealed class KbCard
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public Guid TypeId { get; set; }
    [JsonRequired] public string Title { get; set; } = "";
    public string Notes { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Faction { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Tags { get; set; }
    [JsonRequired] public List<KbValue> Values { get; set; } = new();
    [JsonRequired] public List<KbSource> Sources { get; set; } = new();

    public KbCard Clone() => new()
    {
        Id = Id, TypeId = TypeId, Title = Title, Notes = Notes,
        Faction = Faction,
        Tags = Tags == null ? null : new List<string>(Tags),
        Values = Values.Select(value => value.Clone()).ToList(),
        Sources = Sources.Select(source => source.Clone()).ToList()
    };
    public override string ToString() => Title;
}

public sealed class KbTemplateUse
{
    [JsonRequired] public string TemplateId { get; set; } = "";
    [JsonRequired] public int Version { get; set; } = 1;
    public KbTemplateUse Clone() => new() { TemplateId = TemplateId, Version = Version };
}

public sealed class KnowledgeBase
{
    [JsonRequired] public List<KbType> Types { get; set; } = new();
    [JsonRequired] public List<KbCard> Cards { get; set; } = new();

    /// <summary>
    /// Optional so books written before templates existed stay readable. Only type IDs generated by
    /// this knowledge base matter; the list records which starting points were applied.
    /// </summary>
    public List<KbTemplateUse> AppliedTemplates { get; set; } = new();

    [JsonIgnore] public bool IsEmpty => Types.Count == 0 && Cards.Count == 0;

    public KnowledgeBase Clone() => new()
    {
        Types = Types.Select(type => type.Clone()).ToList(),
        Cards = Cards.Select(card => card.Clone()).ToList(),
        AppliedTemplates = AppliedTemplates.Select(use => use.Clone()).ToList()
    };
    public KbType? FindType(Guid id) => Types.FirstOrDefault(type => type.Id == id);
    public KbCard? FindCard(Guid id) => Cards.FirstOrDefault(card => card.Id == id);
    public IEnumerable<KbCard> CardsOf(Guid typeId) => Cards.Where(card => card.TypeId == typeId);
    public KbField? FindField(Guid fieldId) =>
        Types.SelectMany(type => type.Fields).FirstOrDefault(field => field.Id == fieldId);
    public KbValue? ValueOf(KbCard card, Guid fieldId) =>
        card.Values.FirstOrDefault(value => value.FieldId == fieldId);
}

public enum KbIssueLevel { Error, Warning }

public sealed class KbIssue
{
    public KbIssueLevel Level { get; init; }
    public string Message { get; init; } = "";
    public Guid? TypeId { get; init; }
    public Guid? FieldId { get; init; }
    public Guid? CardId { get; init; }
    public override string ToString() => Message;
    public static KbIssue Error(string message, Guid? typeId = null, Guid? fieldId = null, Guid? cardId = null) =>
        new() { Level = KbIssueLevel.Error, Message = message, TypeId = typeId, FieldId = fieldId, CardId = cardId };
    public static KbIssue Warning(string message, Guid? typeId = null, Guid? fieldId = null, Guid? cardId = null) =>
        new() { Level = KbIssueLevel.Warning, Message = message, TypeId = typeId, FieldId = fieldId, CardId = cardId };
}

/// <summary>Validation and the deliberately conservative destructive-edit rules.</summary>
public static class KnowledgeRules
{
    public static bool TryParseNumber(string? text, out decimal number) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) ||
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out number);

    public static bool HasStoredValue(KbValue? value)
    {
        if (value == null) return false;
        return !string.IsNullOrWhiteSpace(value.Text) || value.Number != null || value.Flag != null ||
            (value.OptionId.HasValue && value.OptionId.Value != Guid.Empty) ||
            (value.References != null && value.References.Count > 0);
    }

    private static int DecimalPlaces(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        return (bits[3] >> 16) & 0x7F;
    }

    public static string? StructuralProblem(KnowledgeBase kb)
    {
        if (kb.Types == null || kb.Cards == null) return T("Kb.Structural.TypeListMissing");
        if (kb.AppliedTemplates == null) return T("Kb.Structural.TemplateListMissing");
        var templateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (KbTemplateUse use in kb.AppliedTemplates)
        {
            if (use == null || string.IsNullOrWhiteSpace(use.TemplateId) || use.Version < 1 ||
                !templateIds.Add(use.TemplateId))
                return T("Kb.Structural.TemplateUseInvalid");
        }
        var typeIds = new HashSet<Guid>();
        var fieldIds = new HashSet<Guid>();
        // Collect every type ID first so a reference field may point at a type defined later.
        foreach (var type in kb.Types)
        {
            if (type == null || type.Fields == null) return T("Kb.Structural.TypeInvalid");
            if (type.Id == Guid.Empty) return T("Kb.Structural.TypeIdMissing");
            if (!typeIds.Add(type.Id)) return T("Kb.Structural.TypeIdDuplicate");
            if (string.IsNullOrWhiteSpace(type.Name)) return T("Kb.Structural.TypeNameEmpty");
        }
        foreach (var type in kb.Types)
        {
            foreach (var field in type.Fields)
            {
                if (field == null || field.Options == null) return T("Kb.Structural.FieldInvalid");
                if (field.Id == Guid.Empty) return T("Kb.Structural.FieldIdMissing");
                if (!fieldIds.Add(field.Id)) return T("Kb.Structural.FieldIdDuplicate");
                if (string.IsNullOrWhiteSpace(field.Name)) return T("Kb.Structural.FieldNameEmpty");
                if (field.TargetTypeId is { } target && !typeIds.Contains(target))
                    return T("Kb.Structural.RefTargetMissing");
                if (field.Kind == KbFieldKind.Choice)
                    foreach (var option in field.Options)
                        if (option == null || option.Id == Guid.Empty) return T("Kb.Structural.OptionIdMissing");
            }
        }
        var cardIds = new HashSet<Guid>();
        foreach (var card in kb.Cards)
        {
            if (card == null || card.Values == null || card.Sources == null) return T("Kb.Structural.CardInvalid");
            if (card.Id == Guid.Empty) return T("Kb.Structural.CardIdMissing");
            if (!cardIds.Add(card.Id)) return T("Kb.Structural.CardIdDuplicate");
            if (!typeIds.Contains(card.TypeId)) return T("Kb.Structural.CardTypeMissing");
            if (string.IsNullOrWhiteSpace(card.Title)) return T("Kb.Structural.CardTitleEmpty");
            if (card.Tags != null && card.Tags.Any(string.IsNullOrWhiteSpace))
                return T("Kb.Structural.CardInvalid");
            foreach (var value in card.Values)
            {
                if (value == null) return T("Kb.Structural.CardInvalid");
                if (value.RelationMeta != null)
                {
                    foreach (var pair in value.RelationMeta)
                    {
                        if (pair.Key == Guid.Empty || pair.Value == null ||
                            !Enum.IsDefined(pair.Value.Category) ||
                            (pair.Value.Strength is { } strength && !Enum.IsDefined(strength)))
                            return T("Kb.Structural.CardInvalid");
                    }
                }
            }
            foreach (var source in card.Sources)
            {
                if (source == null || source.EntryId == Guid.Empty || source.Kind == null ||
                    source.Title == null || source.Text == null ||
                    source.StartOffset is < 0 || source.Length is < 0)
                    return T("Kb.Structural.CardInvalid");
            }
        }
        return null;
    }

    public static List<KbIssue> Validate(KnowledgeBase kb)
    {
        var issues = new List<KbIssue>();
        var typeIds = new HashSet<Guid>();
        var typeNames = new Dictionary<string, KbType>(StringComparer.OrdinalIgnoreCase);
        var fieldIds = new HashSet<Guid>();
        var cardIds = new HashSet<Guid>();

        foreach (var type in kb.Types)
        {
            string name = (type.Name ?? "").Trim();
            if (type.Id == Guid.Empty)
                issues.Add(KbIssue.Error(T("Kb.Structural.TypeIdMissing"), type.Id));
            else if (!typeIds.Add(type.Id))
                issues.Add(KbIssue.Error(T("Kb.Structural.TypeIdDuplicate"), type.Id));
            if (name.Length == 0)
                issues.Add(KbIssue.Error(T("Kb.TypeNameEmpty"), type.Id));
            else if (typeNames.ContainsKey(name))
                issues.Add(KbIssue.Error(T("Kb.TypeNameDuplicate", name), type.Id));
            else
                typeNames[name] = type;

            var fieldNames = new Dictionary<string, KbField>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in type.Fields)
            {
                string fieldName = (field.Name ?? "").Trim();
                if (field.Id == Guid.Empty)
                    issues.Add(KbIssue.Error(T("Kb.TypeFieldIdMissing", name), type.Id, field.Id));
                else if (!fieldIds.Add(field.Id))
                    issues.Add(KbIssue.Error(T("Kb.FieldIdDuplicate", fieldName), type.Id, field.Id));
                if (fieldName.Length == 0)
                    issues.Add(KbIssue.Error(T("Kb.FieldNameEmpty", name), type.Id, field.Id));
                else if (fieldNames.ContainsKey(fieldName))
                    issues.Add(KbIssue.Error(T("Kb.FieldNameDuplicate", name, fieldName), type.Id, field.Id));
                else
                    fieldNames[fieldName] = field;

                if (field.Kind == KbFieldKind.Number)
                {
                    if (field.Min.HasValue && field.Max.HasValue && field.Min.Value > field.Max.Value)
                        issues.Add(KbIssue.Error(T("Kb.MinGreaterMax", fieldName), type.Id, field.Id));
                    if (field.Decimals is < 0 or > 6)
                        issues.Add(KbIssue.Error(T("Kb.DecimalsRange", fieldName), type.Id, field.Id));
                }
                if (field.Kind == KbFieldKind.Choice)
                {
                    if (field.Options.Count == 0)
                        issues.Add(KbIssue.Error(T("Kb.ChoiceNeedsOption", fieldName), type.Id, field.Id));
                    var labels = new Dictionary<string, KbOption>(StringComparer.OrdinalIgnoreCase);
                    var optionIds = new HashSet<Guid>();
                    foreach (var option in field.Options)
                    {
                        string label = (option.Label ?? "").Trim();
                        if (option.Id == Guid.Empty || !optionIds.Add(option.Id))
                            issues.Add(KbIssue.Error(T("Kb.OptionIdInvalid", fieldName), type.Id, field.Id));
                        if (label.Length == 0)
                            issues.Add(KbIssue.Error(T("Kb.OptionNameEmpty", fieldName), type.Id, field.Id));
                        else if (labels.ContainsKey(label))
                            issues.Add(KbIssue.Error(T("Kb.OptionLabelDuplicate", fieldName, label), type.Id, field.Id));
                        else
                            labels[label] = option;
                    }
                }
                if (field.Kind == KbFieldKind.Reference)
                {
                    if (field.TargetTypeId is not { } target)
                    {
                        if (!field.AnyTarget)
                            issues.Add(KbIssue.Error(T("Kb.RefNoTarget", fieldName), type.Id, field.Id));
                    }
                    else if (!typeIds.Contains(target) && !kb.Types.Any(candidate => candidate.Id == target))
                        issues.Add(KbIssue.Error(T("Kb.RefTargetMissing", fieldName), type.Id, field.Id));
                }
            }
        }

        var cardNamesByType = new Dictionary<Guid, Dictionary<string, KbCard>>();
        foreach (var card in kb.Cards)
        {
            if (card.Id == Guid.Empty)
                issues.Add(KbIssue.Error(T("Kb.Structural.CardIdMissing"), cardId: card.Id));
            else if (!cardIds.Add(card.Id))
                issues.Add(KbIssue.Error(T("Kb.Structural.CardIdDuplicate"), cardId: card.Id));

            var type = kb.FindType(card.TypeId);
            string cardTitle = (card.Title ?? "").Trim();
            if (type == null)
            {
                issues.Add(KbIssue.Error(T("Kb.CardTypeMissing", cardTitle), cardId: card.Id));
                continue;
            }
            if (cardTitle.Length == 0)
                issues.Add(KbIssue.Error(T("Kb.CardTitleEmpty"), type.Id, cardId: card.Id));
            else if (!type.IsCharacter)
            {
                // Non-character knowledge keeps its old "one card per name" rule. A character's
                // name is only a label: two people may share it, and the card id is the identity.
                if (!cardNamesByType.TryGetValue(type.Id, out var names))
                    cardNamesByType[type.Id] = names = new Dictionary<string, KbCard>(StringComparer.OrdinalIgnoreCase);
                if (names.TryGetValue(cardTitle, out _))
                    issues.Add(KbIssue.Error(T("Kb.CardTitleDuplicate", type.Name, cardTitle), type.Id, cardId: card.Id));
                else
                    names[cardTitle] = card;
            }

            var seenValues = new HashSet<Guid>();
            foreach (var value in card.Values)
            {
                if (!seenValues.Add(value.FieldId))
                    issues.Add(KbIssue.Error(T("Kb.DuplicateValue", cardTitle), type.Id, value.FieldId, card.Id));
                var field = type.Fields.FirstOrDefault(candidate => candidate.Id == value.FieldId);
                if (field == null)
                {
                    // Never drop unknown values: a removed/corrupt field keeps its original data.
                    if (HasStoredValue(value))
                        issues.Add(KbIssue.Warning(
                            T("Kb.UnknownFieldKept", cardTitle), type.Id, value.FieldId, card.Id));
                    continue;
                }
                ValidateValue(kb, type, field, card, value, issues);
            }

            foreach (var field in type.Fields)
            {
                if (!field.Required) continue;
                var value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
                if (HasRequiredValue(field, value)) continue;
                if (field.Kind == KbFieldKind.Number && value != null &&
                    !string.IsNullOrWhiteSpace(value.Text) && value.Number == null)
                    continue; // already reported as an invalid number
                issues.Add(KbIssue.Error(T("Kb.RequiredMissing", cardTitle, field.Name), type.Id, field.Id, card.Id));
            }
        }
        return issues;
    }

    private static bool HasRequiredValue(KbField field, KbValue? value)
    {
        if (value == null) return false;
        return field.Kind switch
        {
            KbFieldKind.Boolean => value.Flag.HasValue,
            KbFieldKind.Choice => value.OptionId is { } option && option != Guid.Empty &&
                field.Options.Any(candidate => candidate.Id == option),
            KbFieldKind.Reference => value.References is { Count: > 0 },
            KbFieldKind.Number => value.Number.HasValue,
            _ => !string.IsNullOrWhiteSpace(value.Text)
        };
    }

    private static void ValidateValue(KnowledgeBase kb, KbType type, KbField field, KbCard card,
        KbValue value, List<KbIssue> issues)
    {
        string cardTitle = card.Title;
        switch (field.Kind)
        {
            case KbFieldKind.Number:
                if (!string.IsNullOrWhiteSpace(value.Text) && !value.Number.HasValue)
                {
                    issues.Add(KbIssue.Error(
                        T("Kb.NumberInvalid", cardTitle, field.Name, value.Text), type.Id, field.Id, card.Id));
                    break;
                }
                if (value.Number is not { } number) break;
                if (field.Min is { } min && number < min)
                    issues.Add(KbIssue.Error(
                        T("Kb.BelowMin", cardTitle, field.Name, min.ToString(CultureInfo.InvariantCulture), field.Unit),
                        type.Id, field.Id, card.Id));
                if (field.Max is { } max && number > max)
                    issues.Add(KbIssue.Error(
                        T("Kb.AboveMax", cardTitle, field.Name, max.ToString(CultureInfo.InvariantCulture), field.Unit),
                        type.Id, field.Id, card.Id));
                if (field.Decimals is { } decimals && DecimalPlaces(number) > decimals)
                    issues.Add(KbIssue.Error(
                        T("Kb.DecimalsExceeded", cardTitle, field.Name, decimals), type.Id, field.Id, card.Id));
                break;
            case KbFieldKind.Choice:
                if (value.OptionId is { } optionId && optionId != Guid.Empty &&
                    !field.Options.Any(option => option.Id == optionId))
                    issues.Add(KbIssue.Error(
                        T("Kb.OptionDeleted", cardTitle, field.Name), type.Id, field.Id, card.Id));
                break;
            case KbFieldKind.Reference:
                if (value.References is not { Count: > 0 }) break;
                if (!field.Multiple && value.References.Count > 1)
                    issues.Add(KbIssue.Error(
                        T("Kb.RefSingleCount", cardTitle, field.Name, value.References.Count),
                        type.Id, field.Id, card.Id));
                foreach (Guid reference in value.References)
                {
                    var target = kb.FindCard(reference);
                    if (target == null)
                        issues.Add(KbIssue.Error(
                            T("Kb.RefMissing", cardTitle, field.Name), type.Id, field.Id, card.Id));
                    else if (field.TargetTypeId is { } targetTypeId && target.TypeId != targetTypeId)
                    {
                        string targetName = kb.FindType(target.TypeId)?.Name ?? T("Kb.UnknownType");
                        string wantedName = kb.FindType(targetTypeId)?.Name ?? T("Kb.UnknownType");
                        issues.Add(KbIssue.Error(
                            T("Kb.RefWrongType", cardTitle, field.Name, wantedName, targetName),
                            type.Id, field.Id, card.Id));
                    }
                }
                break;
        }
    }

    /// <summary>Deleting anything that already holds data is refused with an explanation, not applied.</summary>
    public static string? TypeDeleteBlock(KnowledgeBase kb, KbType type)
    {
        int cards = kb.Cards.Count(card => card.TypeId == type.Id);
        if (cards > 0)
            return T("Kb.TypeInUse", type.Name, cards);
        int fields = kb.Types.SelectMany(candidate => candidate.Fields)
            .Count(field => field.Kind == KbFieldKind.Reference && field.TargetTypeId == type.Id);
        if (fields > 0)
            return T("Kb.RefFieldInUse", fields, type.Name);
        return null;
    }

    public static string? FieldDeleteBlock(KnowledgeBase kb, KbType type, KbField field)
    {
        int used = kb.CardsOf(type.Id).Count(card =>
            card.Values.Any(value => value.FieldId == field.Id && HasStoredValue(value)));
        if (used > 0)
            return T("Kb.FieldInUse", field.Name, used);
        return null;
    }

    public static string? OptionDeleteBlock(KnowledgeBase kb, KbField field, KbOption option)
    {
        int used = kb.Cards.Count(card =>
            card.Values.Any(value => value.FieldId == field.Id && value.OptionId == option.Id));
        if (used > 0)
            return T("Kb.OptionInUse", option.Label, used);
        return null;
    }

    /// <summary>Deleting a card that other cards reference would silently break their relations.</summary>
    public static string? CardDeleteBlock(KnowledgeBase kb, KbCard card)
    {
        var referrers = kb.Cards.Where(candidate => candidate.Id != card.Id &&
            candidate.Values.Any(value => value.References?.Contains(card.Id) == true)).ToList();
        if (referrers.Count == 0) return null;
        string names = string.Join("、", referrers.Take(3).Select(item => $"「{item.Title}」"));
        if (referrers.Count > 3) names += T("Kb.ReferrersMore", referrers.Count);
        return T("Kb.CardReferenced", card.Title, names);
    }

    public static string? KindChangeBlock(KnowledgeBase kb, KbType type, KbField field, KbFieldKind target)
    {
        if (field.Kind == target) return null;
        bool textToText = field.Kind is KbFieldKind.SingleLine or KbFieldKind.Multiline &&
            target is KbFieldKind.SingleLine or KbFieldKind.Multiline;
        if (textToText) return null;
        int used = kb.CardsOf(type.Id).Count(card =>
            card.Values.Any(value => value.FieldId == field.Id && HasStoredValue(value)));
        if (used > 0)
            return T("Kb.KindChangeBlocked", field.Name, used, KbFieldKindLabels.Of(target));
        return null;
    }

    public static string? ReferenceTargetChangeBlock(KnowledgeBase kb, KbField field, Guid? targetTypeId, bool multiple)
    {
        if (field.Kind != KbFieldKind.Reference) return null;
        if (field.TargetTypeId == targetTypeId && field.Multiple == multiple) return null;
        int used = kb.Cards.Count(card => card.Values.Any(value =>
            value.FieldId == field.Id && value.References is { Count: > 0 }));
        if (used > 0)
            return T("Kb.RefTargetChangeBlocked", field.Name, used);
        return null;
    }
}
