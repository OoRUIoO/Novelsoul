using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novelsoul;

/// <summary>Three-tier hardware presets for local Ollama models.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AiHardwareTier
{
    Light,
    Standard,
    Enhanced
}

/// <summary>Classified host scope for Ollama endpoint safety checks.</summary>
public enum AiHostScope
{
    Loopback,
    PrivateLan,
    PublicOrInvalid
}

/// <summary>Recommended model &amp; context budget for one hardware tier.</summary>
public sealed record AiTierPreset(
    AiHardwareTier Tier,
    string RecommendedModel,
    string FallbackModel,
    int ContextBudgetChars,
    int OllamaNumCtx);

/// <summary>Hardware detection summary returned by <see cref="AiHardwareDetector"/>.</summary>
public sealed record AiHardwareReport(
    AiHardwareTier RecommendedTier,
    string? GpuName,
    int? VramMegabytes,
    long SystemMemoryMegabytes,
    string Summary);

/// <summary>
/// Persisted local AI (Ollama) preferences. Stored beside the shelf in ai-settings.json,
/// never inside individual book files.
/// </summary>
public sealed class AiSettings
{
    public const int CurrentVersion = 1;
    public const string DefaultEndpoint = "http://127.0.0.1:11434";
    public const string DefaultEmbeddingModel = "nomic-embed-text";
    public const double DefaultTemperature = 0.7;

    public int Version { get; set; } = CurrentVersion;
    public string Endpoint { get; set; } = DefaultEndpoint;
    public AiHardwareTier Tier { get; set; } = AiHardwareTier.Standard;
    public string Model { get; set; } = "qwen3:8b";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EmbeddingModel { get; set; } = DefaultEmbeddingModel;
    public double Temperature { get; set; } = DefaultTemperature;
    public bool AllowLanEndpoint { get; set; }
    public bool HardwareDetectedOnce { get; set; }
    public bool IncludeCurrentChapter { get; set; } = true;
    public bool IncludeCharacters { get; set; }
    public bool IncludeCodex { get; set; }

    public AiSettings Clone() => new()
    {
        Version = Version,
        Endpoint = Endpoint,
        Tier = Tier,
        Model = Model,
        EmbeddingModel = EmbeddingModel,
        Temperature = Temperature,
        AllowLanEndpoint = AllowLanEndpoint,
        HardwareDetectedOnce = HardwareDetectedOnce,
        IncludeCurrentChapter = IncludeCurrentChapter,
        IncludeCharacters = IncludeCharacters,
        IncludeCodex = IncludeCodex
    };
}

/// <summary>Pure rules for hardware tier presets, endpoint safety validation, and settings normalization.</summary>
public static class AiSettingsRules
{
    public static readonly IReadOnlyList<AiTierPreset> AllPresets = new[]
    {
        new AiTierPreset(AiHardwareTier.Light, "qwen3:4b", "qwen3:1.7b", 4096, 4096),
        new AiTierPreset(AiHardwareTier.Standard, "qwen3:8b", "qwen3:4b", 8192, 8192),
        new AiTierPreset(AiHardwareTier.Enhanced, "qwen3:14b", "qwen3:8b", 16384, 16384)
    };

    public static readonly IReadOnlyList<string> RecommendedModels = new[]
    {
        "qwen3:1.7b",
        "qwen3:4b",
        "qwen3:8b",
        "qwen3:14b"
    };

    public static AiTierPreset GetPreset(AiHardwareTier tier) => tier switch
    {
        AiHardwareTier.Light => AllPresets[0],
        AiHardwareTier.Enhanced => AllPresets[2],
        _ => AllPresets[1]
    };

    public static string TierLabel(AiHardwareTier tier) => tier switch
    {
        AiHardwareTier.Light => Localization.T("Ai.Tier.Light"),
        AiHardwareTier.Enhanced => Localization.T("Ai.Tier.Enhanced"),
        _ => Localization.T("Ai.Tier.Standard")
    };

    public static string TierDescription(AiHardwareTier tier) => tier switch
    {
        AiHardwareTier.Light => Localization.T("Ai.Tier.LightDesc"),
        AiHardwareTier.Enhanced => Localization.T("Ai.Tier.EnhancedDesc"),
        _ => Localization.T("Ai.Tier.StandardDesc")
    };

    public static void ApplyTierPreset(AiSettings settings, AiHardwareTier tier, bool resetModel = true)
    {
        settings.Tier = tier;
        if (resetModel)
            settings.Model = GetPreset(tier).RecommendedModel;
    }

    public static void Normalize(AiSettings settings)
    {
        settings.Version = AiSettings.CurrentVersion;
        if (!Enum.IsDefined(typeof(AiHardwareTier), settings.Tier))
            settings.Tier = AiHardwareTier.Standard;

        if (string.IsNullOrWhiteSpace(settings.Endpoint))
            settings.Endpoint = AiSettings.DefaultEndpoint;
        else
            settings.Endpoint = settings.Endpoint.Trim().TrimEnd('/');

        if (string.IsNullOrWhiteSpace(settings.Model))
            settings.Model = GetPreset(settings.Tier).RecommendedModel;
        else
            settings.Model = settings.Model.Trim();

        settings.EmbeddingModel = string.IsNullOrWhiteSpace(settings.EmbeddingModel)
            ? ""
            : settings.EmbeddingModel.Trim();

        if (double.IsNaN(settings.Temperature) || double.IsInfinity(settings.Temperature))
            settings.Temperature = AiSettings.DefaultTemperature;
        else
            settings.Temperature = Math.Clamp(Math.Round(settings.Temperature, 2), 0.0, 2.0);
    }

    public static AiHostScope ClassifyHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return AiHostScope.PublicOrInvalid;

        string trimmed = host.Trim().Trim('[', ']');
        if (trimmed.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return AiHostScope.Loopback;

        if (IPAddress.TryParse(trimmed, out IPAddress? ip))
        {
            if (IPAddress.IsLoopback(ip))
                return AiHostScope.Loopback;

            if (ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();

            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                byte[] b = ip.GetAddressBytes();
                if (b[0] == 10) return AiHostScope.PrivateLan;
                if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return AiHostScope.PrivateLan;
                if (b[0] == 192 && b[1] == 168) return AiHostScope.PrivateLan;
                if (b[0] == 169 && b[1] == 254) return AiHostScope.PrivateLan;
                return AiHostScope.PublicOrInvalid;
            }

            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                byte[] b = ip.GetAddressBytes();
                if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal) return AiHostScope.PrivateLan;
                if ((b[0] & 0xFE) == 0xFC) return AiHostScope.PrivateLan; // fc00::/7 ULA
                return AiHostScope.PublicOrInvalid;
            }

            return AiHostScope.PublicOrInvalid;
        }

        if (trimmed.EndsWith(".local", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 6)
            return AiHostScope.PrivateLan;

        return AiHostScope.PublicOrInvalid;
    }

    public static bool ValidateEndpoint(
        string? rawEndpoint,
        bool allowLan,
        out Uri? baseUri,
        out string errorMessage)
    {
        baseUri = null;
        errorMessage = "";

        if (string.IsNullOrWhiteSpace(rawEndpoint))
        {
            errorMessage = Localization.T("Ai.Err.InvalidUrl");
            return false;
        }

        string trimmed = rawEndpoint.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri))
        {
            errorMessage = Localization.T("Ai.Err.InvalidUrl");
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = Localization.T("Ai.Err.InvalidScheme");
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrWhiteSpace(uri.Host))
        {
            errorMessage = Localization.T("Ai.Err.InvalidUrl");
            return false;
        }

        AiHostScope scope = ClassifyHost(uri.Host);
        if (scope == AiHostScope.PublicOrInvalid)
        {
            errorMessage = Localization.T("Ai.Err.PublicBlocked");
            return false;
        }

        if (scope == AiHostScope.PrivateLan && !allowLan)
        {
            errorMessage = Localization.T("Ai.Err.LanNotAllowed");
            return false;
        }

        var builder = new UriBuilder(uri.Scheme, uri.Host, uri.Port);
        baseUri = builder.Uri;
        return true;
    }
}

/// <summary>
/// Lightweight hardware detector that checks NVIDIA VRAM via nvidia-smi (&lt;= 1200 ms timeout)
/// and system RAM via GC memory info. Never throws and never runs during application startup.
/// </summary>
public static class AiHardwareDetector
{
    public const int StandardMinVramMb = 6000;
    public const int EnhancedMinVramMb = 12000;

    public static AiHardwareTier RecommendTier(int? vramMb, long systemRamMb)
    {
        _ = systemRamMb;
        if (vramMb is >= EnhancedMinVramMb) return AiHardwareTier.Enhanced;
        if (vramMb is >= StandardMinVramMb) return AiHardwareTier.Standard;
        return AiHardwareTier.Light;
    }

    public static (string? GpuName, int? VramMegabytes) ParseNvidiaSmiOutput(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout)) return (null, null);

        string? bestName = null;
        int? bestVram = null;

        using var reader = new StringReader(stdout);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            int comma = trimmed.LastIndexOf(',');
            if (comma <= 0 || comma >= trimmed.Length - 1) continue;

            string name = trimmed[..comma].Trim();
            string vramText = trimmed[(comma + 1)..].Trim();
            if (double.TryParse(vramText, NumberStyles.Float, CultureInfo.InvariantCulture, out double vramDouble) &&
                vramDouble > 0 && vramDouble < 1_000_000)
            {
                int vram = (int)Math.Round(vramDouble);
                if (bestVram == null || vram > bestVram.Value)
                {
                    bestName = string.IsNullOrWhiteSpace(name) ? "NVIDIA GPU" : name;
                    bestVram = vram;
                }
            }
        }

        return (bestName, bestVram);
    }

    public static AiHardwareReport BuildReport(string? gpuName, int? vramMb, long systemRamMb)
    {
        AiHardwareTier tier = RecommendTier(vramMb, systemRamMb);
        string tierName = AiSettingsRules.TierLabel(tier);
        string ramGb = Math.Max(1, Math.Round(systemRamMb / 1024.0, 0)).ToString("0", CultureInfo.InvariantCulture);

        string summary = !string.IsNullOrWhiteSpace(gpuName) && vramMb is > 0
            ? Localization.T("Ai.Hw.WithGpu",
                gpuName,
                Math.Round(vramMb.Value / 1024.0, 1).ToString("0.#", CultureInfo.InvariantCulture),
                ramGb,
                tierName)
            : Localization.T("Ai.Hw.NoGpu", ramGb, tierName);

        return new AiHardwareReport(tier, gpuName, vramMb, systemRamMb, summary);
    }

    public static AiHardwareReport Detect()
    {
        long systemRamMb = 0;
        try
        {
            long bytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            if (bytes > 0) systemRamMb = bytes / (1024 * 1024);
        }
        catch
        {
        }

        (string? gpuName, int? vramMb) = ProbeNvidiaSmi();
        return BuildReport(gpuName, vramMb, systemRamMb);
    }

    private static (string? GpuName, int? VramMegabytes) ProbeNvidiaSmi()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-gpu=name,memory.total --format=csv,noheader,nounits",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using Process? proc = Process.Start(psi);
            if (proc == null) return (null, null);

            Task<string> readTask = proc.StandardOutput.ReadToEndAsync();
            if (!proc.WaitForExit(1200))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return (null, null);
            }
            if (proc.ExitCode != 0) return (null, null);

            string output = readTask.Wait(300) ? readTask.Result : "";
            return ParseNvidiaSmiOutput(output);
        }
        catch
        {
            return (null, null);
        }
    }
}

/// <summary>Atomic, fault-tolerant reader/writer for <see cref="AiSettings"/>.</summary>
public static class AiSettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static AiSettings Load(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return new AiSettings();
            string raw = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<AiSettings>(raw);
            if (parsed == null || parsed.Version != AiSettings.CurrentVersion)
                return new AiSettings();
            AiSettingsRules.Normalize(parsed);
            return parsed;
        }
        catch
        {
            return new AiSettings();
        }
    }

    public static void Save(string? path, AiSettings settings)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        AiSettingsRules.Normalize(settings);
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(settings, Options);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }
}
