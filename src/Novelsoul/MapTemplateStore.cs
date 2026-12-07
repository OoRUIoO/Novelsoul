using System.IO;
using System.Text.Json;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Manages local user map templates and `.novelsoul-map.json` import/export. All files are
/// strictly validated against <see cref="MapTemplateRules"/> before entering the library or a book.
/// </summary>
public sealed class MapTemplateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Root { get; }

    public MapTemplateStore(string? root = null)
    {
        Root = Path.TrimEndingDirectorySeparator(root ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Novelsoul", "MapTemplates"));
    }

    public string PathFor(Guid id) => Path.Combine(Root, id.ToString("N") + MapTemplate.FileExtension);

    public List<MapTemplate> LoadUserTemplates(List<string>? errors = null)
    {
        var result = new List<MapTemplate>();
        if (!Directory.Exists(Root)) return result;

        foreach (string path in Directory.GetFiles(Root, "*" + MapTemplate.FileExtension))
        {
            try
            {
                var template = ReadFile(path);
                template.IsBuiltIn = false;
                result.Add(template);
            }
            catch (Exception ex)
            {
                errors?.Add(Path.GetFileName(path) + ": " + ex.Message);
            }
        }
        return result.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public List<MapTemplate> LoadAll(List<string>? errors = null)
    {
        var all = new List<MapTemplate>(BuiltInMapTemplates.All());
        all.AddRange(LoadUserTemplates(errors));
        return all;
    }

    public MapTemplate SaveUserTemplate(MapTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var copy = template.Clone();
        copy.IsBuiltIn = false;
        if (copy.Id == Guid.Empty) copy.Id = Guid.NewGuid();
        if (BuiltInMapTemplates.IsBuiltInId(copy.Id)) copy.Id = Guid.NewGuid();
        foreach (var marker in copy.Markers) marker.CardId = null;

        if (MapTemplateRules.Validate(copy) is { } problem)
            throw new InvalidDataException(problem);

        Directory.CreateDirectory(Root);
        WriteAtomic(copy, PathFor(copy.Id));
        return copy;
    }

    public void DeleteUserTemplate(Guid id)
    {
        if (BuiltInMapTemplates.IsBuiltInId(id))
            throw new InvalidOperationException("Built-in templates cannot be deleted.");
        string path = PathFor(id);
        if (File.Exists(path)) File.Delete(path);
    }

    public static void ExportTemplate(MapTemplate template, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ArgumentException("Destination path is required.", nameof(destinationPath));

        var copy = template.Clone();
        copy.IsBuiltIn = false;
        foreach (var marker in copy.Markers) marker.CardId = null;

        if (MapTemplateRules.Validate(copy) is { } problem)
            throw new InvalidDataException(problem);

        string? dir = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        WriteAtomic(copy, destinationPath);
    }

    public static MapTemplate ReadFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException(T("M.Tpl.Validation.ReadFailed"), path);

        var info = new FileInfo(path);
        if (info.Length > MapTemplate.MaxFileBytes)
            throw new InvalidDataException(T("M.Tpl.Validation.FileTooLarge",
                Math.Max(1, MapTemplate.MaxFileBytes / (1024 * 1024))));

        byte[] bytes = File.ReadAllBytes(path);
        CheckRawJsonForCardIds(bytes);

        MapTemplate? template;
        try
        {
            template = JsonSerializer.Deserialize<MapTemplate>(bytes);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(T("M.Tpl.Validation.InvalidJson", ex.Message), ex);
        }

        if (MapTemplateRules.Validate(template) is { } problem)
            throw new InvalidDataException(problem);

        template!.IsBuiltIn = false;
        return template;
    }

    public MapTemplate ImportFromFile(string sourcePath, bool saveToLibrary = true)
    {
        var imported = ReadFile(sourcePath);
        if (!saveToLibrary) return imported;

        if (BuiltInMapTemplates.IsBuiltInId(imported.Id) || File.Exists(PathFor(imported.Id)))
            imported.Id = Guid.NewGuid();
        return SaveUserTemplate(imported);
    }

    private static void CheckRawJsonForCardIds(byte[] bytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(bytes);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException(T("M.Tpl.Validation.InvalidJson", "root is not an object"));

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!prop.Name.Equals("Markers", StringComparison.OrdinalIgnoreCase)) continue;
                if (prop.Value.ValueKind != JsonValueKind.Array) break;
                int index = 0;
                foreach (var item in prop.Value.EnumerateArray())
                {
                    index++;
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string markerName = T("M.Position", index);
                    foreach (var mp in item.EnumerateObject())
                    {
                        if (mp.Name.Equals("Name", StringComparison.OrdinalIgnoreCase) &&
                            mp.Value.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(mp.Value.GetString()))
                        {
                            markerName = mp.Value.GetString()!;
                        }
                    }
                    foreach (var mp in item.EnumerateObject())
                    {
                        if (mp.Name.Equals("CardId", StringComparison.OrdinalIgnoreCase) &&
                            mp.Value.ValueKind != JsonValueKind.Null)
                        {
                            throw new InvalidDataException(T("M.Tpl.Validation.CardIdForbidden", markerName));
                        }
                    }
                }
            }
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(T("M.Tpl.Validation.InvalidJson", ex.Message), ex);
        }
    }

    private static void WriteAtomic(MapTemplate template, string targetPath)
    {
        string temp = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(template, JsonOptions);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(temp, targetPath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }
}
