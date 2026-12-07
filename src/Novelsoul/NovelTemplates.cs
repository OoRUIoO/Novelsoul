using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Optional starting points for a knowledge base. A template only describes type and field
/// skeletons: every generated type, field, and option still gets its own GUID, and the author can
/// rename, edit, or delete all of it afterwards. Nothing here is a locked game rule.
/// </summary>
public sealed class TemplateFieldSpec
{
    public required string Name { get; init; }
    public KbFieldKind Kind { get; init; }
    public string Description { get; init; } = "";
    public string Unit { get; init; } = "";
    public decimal? Min { get; init; }
    public decimal? Max { get; init; }
    public int? Decimals { get; init; }
    public bool Multiple { get; init; }
    public string? TargetType { get; init; }
    public IReadOnlyList<string> Options { get; init; } = Array.Empty<string>();
}

public sealed class TemplateTypeSpec
{
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public required IReadOnlyList<TemplateFieldSpec> Fields { get; init; }
}

public sealed class NovelTemplate
{
    public required string Id { get; init; }
    public required int Version { get; init; }
    public required string NameKey { get; init; }
    public required string DescriptionKey { get; init; }
    public required IReadOnlyList<TemplateTypeSpec> Types { get; init; }
    public string DisplayName => T(NameKey);
    public string Description => T(DescriptionKey);
}

/// <summary>One type that a template would create or extend, with only the fields still missing.</summary>
public sealed class TemplatePlanItem
{
    public required KbType Target { get; init; }
    public bool IsNewType { get; init; }
    public required IReadOnlyList<TemplateFieldSpec> Fields { get; init; }
}

public sealed class TemplatePlan
{
    public required NovelTemplate Template { get; init; }
    public required IReadOnlyList<TemplatePlanItem> Items { get; init; }
    public bool AlreadyApplied { get; init; }
    public int AppliedVersion { get; init; }
    public bool HasChanges => Items.Count > 0;
}

public static class NovelTemplates
{
    private static TemplateFieldSpec F(string name, KbFieldKind kind, string description = "",
        string unit = "", decimal? min = null, decimal? max = null, int? decimals = null,
        bool multiple = false, string? target = null, params string[] options) => new()
    {
        Name = name, Kind = kind, Description = description, Unit = unit, Min = min, Max = max,
        Decimals = decimals, Multiple = multiple, TargetType = target, Options = options
    };

    public static IReadOnlyList<NovelTemplate> All { get; } = new List<NovelTemplate>
    {
        new()
        {
            Id = "wangyou", Version = 1,
            NameKey = "Tpl.Wangyou.Name", DescriptionKey = "Tpl.Wangyou.Description",
            Types = new List<TemplateTypeSpec>
            {
                new()
                {
                    Name = "角色", Description = "玩家或 NPC。等级和职业等字段都可改名或删除。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("等级", KbFieldKind.Number, "角色当前等级，仅作记录，范围由作者自定。", "级"),
                        F("职业", KbFieldKind.Reference, "指向本书中的职业卡。", target: "职业"),
                        F("属性说明", KbFieldKind.Multiline, "力量、敏捷等属性由作者自由书写。"),
                        F("装备", KbFieldKind.Reference, "角色当前使用的装备。", multiple: true, target: "装备")
                    }
                },
                new()
                {
                    Name = "职业", Description = "游戏职业或战斗定位。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("定位", KbFieldKind.SingleLine, "例如近战、远程、辅助。"),
                        F("技能", KbFieldKind.Reference, "该职业可用的技能。", multiple: true, target: "技能")
                    }
                },
                new()
                {
                    Name = "装备", Description = "武器、防具或其他道具。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("品质", KbFieldKind.Choice, "品质档位可以按自己的设定增删。", options: new[] { "普通", "精良", "稀有", "史诗", "传说" }),
                        F("属性说明", KbFieldKind.Multiline, "攻击、防御等数值只作记录，不参与计算。"),
                        F("适用职业", KbFieldKind.Reference, "能够使用这件装备的职业。", multiple: true, target: "职业")
                    }
                },
                new()
                {
                    Name = "技能", Description = "主动或被动能力。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("效果", KbFieldKind.Multiline, "技能产生的效果。"),
                        F("消耗", KbFieldKind.SingleLine, "法力、体力或材料消耗。"),
                        F("冷却", KbFieldKind.SingleLine, "冷却时间，格式由作者自定。")
                    }
                },
                new()
                {
                    Name = "任务", Description = "主线、支线或日常任务。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("等级要求", KbFieldKind.Number, "接取任务的等级门槛，范围由作者自定。", "级"),
                        F("奖励", KbFieldKind.Multiline, "经验、物品或声望。"),
                        F("状态", KbFieldKind.Choice, "任务在故事中的进度。", options: new[] { "未接取", "进行中", "已完成" })
                    }
                },
                new()
                {
                    Name = "公会", Description = "玩家组织或 NPC 团体。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("宗旨", KbFieldKind.Multiline, "公会的目标与行事风格。"),
                        F("成员", KbFieldKind.Reference, "属于该公会的角色。", multiple: true, target: "角色")
                    }
                },
                new()
                {
                    Name = "地点", Description = "地图上的城镇、副本或野外区域。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "地点风貌与剧情作用。") }
                }
            }
        },
        new()
        {
            Id = "xuanhuan", Version = 1,
            NameKey = "Tpl.Xuanhuan.Name", DescriptionKey = "Tpl.Xuanhuan.Description",
            Types = new List<TemplateTypeSpec>
            {
                new()
                {
                    Name = "人物", Description = "故事中的角色。境界与势力都只是可选的引用。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("境界", KbFieldKind.Reference, "指本书修炼体系中的某一层。", target: "修炼体系"),
                        F("功法", KbFieldKind.Reference, "人物修习的功法。", multiple: true, target: "功法"),
                        F("特殊能力说明", KbFieldKind.Multiline, "血脉、体质或天赋带来的能力。"),
                        F("所属势力", KbFieldKind.Reference, "人物所属的家族或势力。", multiple: true, target: "家族势力")
                    }
                },
                new()
                {
                    Name = "修炼体系", Description = "本书自定的境界阶梯，没有预设等级数量。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "境界的划分方式与突破条件。") }
                },
                new()
                {
                    Name = "功法", Description = "修炼法门或秘术。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("说明", KbFieldKind.Multiline, "功法的效果与代价。"),
                        F("适用境界", KbFieldKind.Reference, "修炼此功法所需的境界。", target: "修炼体系")
                    }
                },
                new()
                {
                    Name = "天赋", Description = "先天血脉、体质或特殊才能。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "天赋的表现与限制。") }
                },
                new()
                {
                    Name = "家族势力", Description = "家族、宗门或王朝。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("说明", KbFieldKind.Multiline, "势力规模、立场与历史。"),
                        F("地域", KbFieldKind.Reference, "势力所在或控制的区域。", target: "地域")
                    }
                },
                new()
                {
                    Name = "器物", Description = "法宝、兵器或奇物。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "器物的来历与能力。") }
                },
                new()
                {
                    Name = "地域", Description = "大陆、秘境或城池。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "地形、势力与危险。") }
                }
            }
        },
        new()
        {
            Id = "xianxia", Version = 1,
            NameKey = "Tpl.Xianxia.Name", DescriptionKey = "Tpl.Xianxia.Description",
            Types = new List<TemplateTypeSpec>
            {
                new()
                {
                    Name = "人物", Description = "修士或凡人。灵根、修为与宗门都可留空。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("灵根说明", KbFieldKind.Multiline, "灵根属性与资质，由作者自行定义。"),
                        F("修为", KbFieldKind.Reference, "指本书境界体系中的当前层次。", target: "境界"),
                        F("功法", KbFieldKind.Reference, "人物修习的功法。", multiple: true, target: "功法"),
                        F("法宝", KbFieldKind.Reference, "人物持有的法宝。", multiple: true, target: "法宝"),
                        F("修炼限制", KbFieldKind.Multiline, "瓶颈、心魔或体质代价。"),
                        F("所属宗门", KbFieldKind.Reference, "人物所属的宗门。", target: "宗门")
                    }
                },
                new()
                {
                    Name = "境界", Description = "本书自定的修为层次。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "境界特征与突破方式。") }
                },
                new()
                {
                    Name = "功法", Description = "心法、剑诀或其他传承。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "功法效果与修炼条件。") }
                },
                new()
                {
                    Name = "法宝", Description = "飞剑、法器或灵宝。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "法宝的品阶与能力。") }
                },
                new()
                {
                    Name = "丹药", Description = "疗伤、突破或增益丹药。",
                    Fields = new List<TemplateFieldSpec> { F("功效", KbFieldKind.Multiline, "药效、副作用与炼制材料。") }
                },
                new()
                {
                    Name = "宗门", Description = "修行门派或世家。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("说明", KbFieldKind.Multiline, "宗门传承、规矩与立场。"),
                        F("驻地", KbFieldKind.Reference, "宗门所在的洞府或地域。", target: "洞府")
                    }
                },
                new()
                {
                    Name = "洞府", Description = "宗门驻地、秘境或修炼之所。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "洞府位置、阵法与灵脉。") }
                }
            }
        },
        new()
        {
            Id = "slice-of-life", Version = 1,
            NameKey = "Tpl.Casual.Name", DescriptionKey = "Tpl.Casual.Description",
            Types = new List<TemplateTypeSpec>
            {
                new()
                {
                    Name = "人物", Description = "日常故事中的角色。关系与爱好都只是记录。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("性格", KbFieldKind.Multiline, "角色待人接物的方式。"),
                        F("爱好", KbFieldKind.Multiline, "工作之外喜欢做的事。"),
                        F("人际", KbFieldKind.Reference, "与角色有关系的人。", multiple: true, target: "人物")
                    }
                },
                new()
                {
                    Name = "地点", Description = "家、学校、店铺或街区。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "地点的日常氛围。") }
                },
                new()
                {
                    Name = "职业", Description = "角色谋生或学习的方向。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "工作内容与作息。") }
                },
                new()
                {
                    Name = "物品", Description = "有纪念意义或日常使用的物件。",
                    Fields = new List<TemplateFieldSpec> { F("说明", KbFieldKind.Multiline, "物品的来历与意义。") }
                },
                new()
                {
                    Name = "事件", Description = "日常片段或小插曲。",
                    Fields = new List<TemplateFieldSpec>
                    {
                        F("时间", KbFieldKind.SingleLine, "故事内的时间，格式自定。"),
                        F("地点", KbFieldKind.Reference, "事件发生的地点。", target: "地点"),
                        F("日常活动", KbFieldKind.Multiline, "事件中发生的日常活动。")
                    }
                }
            }
        }
    };

    public static NovelTemplate? Find(string id) => All.FirstOrDefault(template => template.Id == id);
}

public static class TemplateInstaller
{
    /// <summary>Lists what would be added without touching the draft.</summary>
    public static TemplatePlan Plan(KnowledgeBase kb, NovelTemplate template)
    {
        // The applied record is the source of truth. Name matching is only for the first install,
        // so renaming or deleting a generated type or field can never make it appear again.
        KbTemplateUse? applied = kb.AppliedTemplates?
            .FirstOrDefault(entry => string.Equals(entry.TemplateId, template.Id, StringComparison.OrdinalIgnoreCase));
        if (applied != null)
        {
            return new TemplatePlan
            {
                Template = template, Items = Array.Empty<TemplatePlanItem>(),
                AlreadyApplied = true, AppliedVersion = applied.Version
            };
        }
        var types = kb.Types.ToDictionary(type => type.Name.Trim(), type => type, StringComparer.OrdinalIgnoreCase);
        var plannedTypes = new Dictionary<string, KbType>(types, StringComparer.OrdinalIgnoreCase);
        var addedFieldNames = new Dictionary<Guid, HashSet<string>>();
        var items = new List<TemplatePlanItem>();

        foreach (TemplateTypeSpec spec in template.Types)
        {
            bool isNew = !plannedTypes.TryGetValue(spec.Name, out KbType? target);
            if (target == null)
            {
                target = new KbType { Name = spec.Name, Description = spec.Description };
                plannedTypes[spec.Name] = target;
            }
            if (!addedFieldNames.TryGetValue(target.Id, out HashSet<string>? known))
                addedFieldNames[target.Id] = known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KbField field in target.Fields) known.Add(field.Name.Trim());
            var missing = new List<TemplateFieldSpec>();
            foreach (TemplateFieldSpec field in spec.Fields)
            {
                if (known.Add(field.Name.Trim())) missing.Add(field);
            }
            if (isNew || missing.Count > 0)
                items.Add(new TemplatePlanItem { Target = target, IsNewType = isNew, Fields = missing });
        }
        return new TemplatePlan { Template = template, Items = items };
    }

    /// <summary>Applies the plan in place. Callers keep the original draft for undoing before save.</summary>
    public static TemplatePlan Apply(KnowledgeBase kb, NovelTemplate template)
    {
        TemplatePlan plan = Plan(kb, template);
        if (plan.AlreadyApplied) return plan;
        var byName = kb.Types.ToDictionary(type => type.Name.Trim(), type => type, StringComparer.OrdinalIgnoreCase);
        // Add every new type before resolving reference fields so forward references work.
        foreach (TemplatePlanItem item in plan.Items)
        {
            if (item.IsNewType && !byName.ContainsKey(item.Target.Name.Trim()))
            {
                kb.Types.Add(item.Target);
                byName[item.Target.Name.Trim()] = item.Target;
            }
        }
        foreach (TemplatePlanItem item in plan.Items)
        {
            KbType type = byName[item.Target.Name.Trim()];
            foreach (TemplateFieldSpec spec in item.Fields)
            {
                var field = new KbField
                {
                    Name = spec.Name, Kind = spec.Kind, Description = spec.Description, Unit = spec.Unit,
                    Min = spec.Min, Max = spec.Max, Decimals = spec.Decimals, Multiple = spec.Multiple
                };
                if (spec.Kind == KbFieldKind.Reference)
                {
                    if (spec.TargetType != null && byName.TryGetValue(spec.TargetType, out KbType? target))
                        field.TargetTypeId = target.Id;
                }
                if (spec.Kind == KbFieldKind.Choice)
                    foreach (string option in spec.Options)
                        field.Options.Add(new KbOption { Label = option });
                type.Fields.Add(field);
            }
        }

        kb.AppliedTemplates ??= new List<KbTemplateUse>();
        KbTemplateUse? use = kb.AppliedTemplates.FirstOrDefault(entry => entry.TemplateId == template.Id);
        if (use == null)
            kb.AppliedTemplates.Add(new KbTemplateUse { TemplateId = template.Id, Version = template.Version });
        else
            use.Version = template.Version;
        return plan;
    }
}
