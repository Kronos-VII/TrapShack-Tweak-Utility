using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace TrapShack.Core.Drivers;

/// <summary>
/// Checks a downloaded file with Windows' own trust check (the same one behind "Verified publisher" in the UAC prompt),
/// then makes sure the signer is exactly the company it should be. Anything else is refused.
/// </summary>
public static class Signature
{
    public static (bool Ok, string Signer, string Message) Verify(string path, string expectedSigner)
    {
        if (!File.Exists(path)) return (false, "", "The downloaded file is missing.");

        var trust = WinTrust(path);
        if (trust != 0)
            return (false, "", $"Windows says the file's digital signature isn't valid (0x{trust:X8}). It was not run.");

        string signer;
        try
        {
#pragma warning disable SYSLIB0057
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            signer = cert.GetNameInfo(X509NameType.SimpleName, false) ?? "";
        }
        catch (Exception ex) { return (false, "", "The file isn't signed: " + ex.Message); }

        if (!SameCompany(signer, expectedSigner))
            return (false, signer, $"The file is signed by \"{signer}\", not \"{expectedSigner}\". It was not run.");
        return (true, signer, $"Signed by {signer}");
    }

    /// <summary>
    /// "Advanced Micro Devices", "Advanced Micro Devices, Inc." and "ADVANCED MICRO DEVICES INC" are the same company:
    /// only the legal suffix and punctuation differ. The name itself must match in full.
    /// </summary>
    public static bool SameCompany(string a, string b)
    {
        static string Norm(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s.ToLowerInvariant(), @"[^a-z0-9 ]", " ");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\b(inc|incorporated|corp|corporation|ltd|limited|llc|co)\b", " ");
            return System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        }
        var x = Norm(a);
        return x.Length > 0 && x == Norm(b);
    }

    // ------------------------------------------------------------------------------------------ WinVerifyTrust
    static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, ref WINTRUST_DATA pWVTData);

    const uint WTD_UI_NONE = 2, WTD_REVOKE_NONE = 0, WTD_CHOICE_FILE = 1, WTD_STATEACTION_VERIFY = 1, WTD_STATEACTION_CLOSE = 2;

    static int WinTrust(string path)
    {
        var file = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(), pcwszFilePath = path };
        var pFile = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
        try
        {
            Marshal.StructureToPtr(file, pFile, false);
            var data = new WINTRUST_DATA
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                dwUIChoice = WTD_UI_NONE,
                fdwRevocationChecks = WTD_REVOKE_NONE,
                dwUnionChoice = WTD_CHOICE_FILE,
                pFile = pFile,
                dwStateAction = WTD_STATEACTION_VERIFY,
            };
            var result = WinVerifyTrust(new IntPtr(-1), GenericVerifyV2, ref data);
            data.dwStateAction = WTD_STATEACTION_CLOSE;
            WinVerifyTrust(new IntPtr(-1), GenericVerifyV2, ref data);
            return result;
        }
        finally
        {
            Marshal.DestroyStructure<WINTRUST_FILE_INFO>(pFile);
            Marshal.FreeHGlobal(pFile);
        }
    }
}
