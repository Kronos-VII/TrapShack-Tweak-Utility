using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace TrapShack.Core;

/// <summary>Who the app is running as, and keeping its data folder safe from programs without administrator rights.</summary>
public static class Privileges
{
    static readonly Lazy<bool> Admin = new(() =>
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    });

    /// <summary>Set by the dry-run tests only.</summary>
    internal static bool? DryRunAdmin;

    public static bool IsAdmin => DryRunAdmin ?? Admin.Value;

    /// <summary>Whether this account has a second set of rights without the administrator's: only while User Account Control is in force.</summary>
    internal static bool HasUserAccountControl()
    {
        using var id = WindowsIdentity.GetCurrent();
        return GetTokenInformation(id.Token, 18, out var kind, sizeof(int), out _) && kind != 1;   // TokenElevationType; 1 is "default": no second set
    }

    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int needed);

    /// <summary>
    /// The signed-in account when it isn't the account TrapShack runs as (a standard user who typed another account's
    /// administrator password), or null. Personal settings would then go to the wrong account, so the app says so.
    /// </summary>
    public static string? OtherSignedInUser()
    {
        try
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, -1 /* this session */, 5 /* WTSUserName */, out var buffer, out _)) return null;
            string user;
            try { user = Marshal.PtrToStringUni(buffer) ?? ""; }
            finally { WTSFreeMemory(buffer); }
            return user.Length > 0 && !string.Equals(user, Environment.UserName, StringComparison.OrdinalIgnoreCase) ? user : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Creates a folder only administrators can write to (everyone may read it). TrapShack runs with administrator
    /// rights, so anything it reads back or starts must not be replaceable by an ordinary program.
    /// </summary>
    public static void SecureFolder(string path)
    {
        var dir = new DirectoryInfo(path);
        if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException($"{path} is a link to somewhere else, so TrapShack won't use it.");
        dir.Create();

        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        const InheritanceFlags children = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

        var acl = new DirectorySecurity();
        acl.SetOwner(admins);
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        Allow(admins, FileSystemRights.FullControl);
        Allow(system, FileSystemRights.FullControl);
        Allow(users, FileSystemRights.ReadAndExecute);
        dir.SetAccessControl(acl);

        void Allow(SecurityIdentifier who, FileSystemRights rights) =>
            acl.AddAccessRule(new FileSystemAccessRule(who, rights, children, PropagationFlags.None, AccessControlType.Allow));
    }

    [DllImport("wtsapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "WTSQuerySessionInformationW")]
    static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll")]
    static extern void WTSFreeMemory(IntPtr memory);
}
