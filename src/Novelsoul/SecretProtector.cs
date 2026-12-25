using System.Runtime.InteropServices;
using System.Text;

namespace Novelsoul;

/// <summary>
/// Zero-dependency Windows DPAPI secret protector using Win32 crypt32.dll directly.
/// API keys are bound to the current Windows user account and never stored inside book JSON files.
/// </summary>
public static class SecretProtector
{
    public const string DpapiPrefix = "dpapi:";
    private const int CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    /// <summary>Encrypts a secret string for the current Windows user using DPAPI.</summary>
    public static string Protect(string? plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            return "";

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("DPAPI secret protection is only supported on Windows.");

        byte[] inputBytes = Encoding.UTF8.GetBytes(plainText.Trim());
        IntPtr inputPtr = Marshal.AllocHGlobal(inputBytes.Length);
        try
        {
            Marshal.Copy(inputBytes, 0, inputPtr, inputBytes.Length);
            var inBlob = new DataBlob { cbData = inputBytes.Length, pbData = inputPtr };
            if (!CryptProtectData(ref inBlob, "NovelsoulApiKey", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out DataBlob outBlob))
            {
                int err = Marshal.GetLastWin32Error();
                throw new InvalidOperationException($"DPAPI CryptProtectData failed (Win32 error {err}).");
            }

            try
            {
                byte[] cipherBytes = new byte[outBlob.cbData];
                if (outBlob.cbData > 0)
                    Marshal.Copy(outBlob.pbData, cipherBytes, 0, outBlob.cbData);
                return DpapiPrefix + Convert.ToBase64String(cipherBytes);
            }
            finally
            {
                if (outBlob.pbData != IntPtr.Zero)
                    LocalFree(outBlob.pbData);
            }
        }
        finally
        {
            Array.Clear(inputBytes, 0, inputBytes.Length);
            Marshal.FreeHGlobal(inputPtr);
        }
    }

    /// <summary>Attempts to decrypt a DPAPI-protected secret string. Never throws on corrupt input.</summary>
    public static bool TryUnprotect(string? protectedText, out string plainText)
    {
        plainText = "";
        if (string.IsNullOrWhiteSpace(protectedText))
            return false;

        if (!OperatingSystem.IsWindows())
            return false;

        string trimmed = protectedText.Trim();
        if (!trimmed.StartsWith(DpapiPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        string base64 = trimmed[DpapiPrefix.Length..];
        byte[] cipherBytes;
        try
        {
            cipherBytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return false;
        }

        if (cipherBytes.Length == 0)
            return false;

        IntPtr cipherPtr = Marshal.AllocHGlobal(cipherBytes.Length);
        try
        {
            Marshal.Copy(cipherBytes, 0, cipherPtr, cipherBytes.Length);
            var inBlob = new DataBlob { cbData = cipherBytes.Length, pbData = cipherPtr };
            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out DataBlob outBlob))
                return false;

            try
            {
                if (outBlob.cbData <= 0 || outBlob.pbData == IntPtr.Zero)
                    return false;

                byte[] plainBytes = new byte[outBlob.cbData];
                try
                {
                    Marshal.Copy(outBlob.pbData, plainBytes, 0, outBlob.cbData);
                    plainText = Encoding.UTF8.GetString(plainBytes);
                    return !string.IsNullOrEmpty(plainText);
                }
                finally
                {
                    Array.Clear(plainBytes, 0, plainBytes.Length);
                }
            }
            finally
            {
                if (outBlob.pbData != IntPtr.Zero)
                    LocalFree(outBlob.pbData);
            }
        }
        catch
        {
            plainText = "";
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(cipherPtr);
        }
    }

    public static string DefaultEnvVarName(AiProviderKind provider) => provider switch
    {
        AiProviderKind.DeepSeek => "DEEPSEEK_API_KEY",
        AiProviderKind.GeminiApi => "GEMINI_API_KEY",
        AiProviderKind.OpenAiCompatible => "OPENAI_API_KEY",
        _ => ""
    };

    /// <summary>
    /// Resolves the effective API key for a profile from DPAPI storage and/or environment variables.
    /// </summary>
    public static string ResolveApiKey(AiProfile profile, Func<string, string?>? envGetter = null)
    {
        if (profile == null) return "";
        if (profile.Provider is AiProviderKind.Ollama or AiProviderKind.CodexCli or AiProviderKind.GeminiCli)
            return "";

        Func<string, string?> getEnv = envGetter ?? Environment.GetEnvironmentVariable;
        string envVar = !string.IsNullOrWhiteSpace(profile.EnvVarName)
            ? profile.EnvVarName.Trim()
            : DefaultEnvVarName(profile.Provider);

        string fromEnv = !string.IsNullOrEmpty(envVar) ? (getEnv(envVar)?.Trim() ?? "") : "";
        string fromDpapi = TryUnprotect(profile.EncryptedApiKey, out string unprotected) ? unprotected.Trim() : "";

        if (profile.PreferEnvVar)
            return !string.IsNullOrEmpty(fromEnv) ? fromEnv : fromDpapi;

        return !string.IsNullOrEmpty(fromDpapi) ? fromDpapi : fromEnv;
    }

    /// <summary>Returns a masked placeholder suitable for UI status display without revealing secrets.</summary>
    public static string MaskSecret(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret)) return "";
        string trimmed = secret.Trim();
        if (trimmed.Length <= 6) return "••••••";
        return $"{trimmed[..3]}••••{trimmed[^2..]}";
    }
}
