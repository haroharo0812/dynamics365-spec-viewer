using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace D365SpecViewer.Core;

/// <summary>
/// Windows の資格情報マネージャーにパスワードを預ける。
/// 設定ファイルにパスワードを書かないための置き場所。
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsCredentialStore
{
    /// <summary>SMTP のパスワードを入れる資格情報の名前。</summary>
    public const string SmtpTarget = "D365SpecViewer/SMTP";

    private const uint CredTypeGeneric = 1;
    private const uint CredPersistLocalMachine = 2;

    /// <summary>資格情報を保存する。</summary>
    public static bool Save(string target, string userName, string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = target,
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = blob,
                Persist = CredPersistLocalMachine,
                UserName = userName.Length > 0 ? userName : target,
            };

            return CredWriteW(ref credential, 0);
        }
        finally
        {
            Marshal.FreeHGlobal(blob);
        }
    }

    /// <summary>資格情報を読む。無ければ null。</summary>
    public static (string UserName, string Secret)? Read(string target)
    {
        if (!CredReadW(target, CredTypeGeneric, 0, out var handle))
        {
            return null;
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(handle);
            var bytes = new byte[credential.CredentialBlobSize];
            if (credential.CredentialBlobSize > 0)
            {
                Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
            }

            return (credential.UserName ?? "", Encoding.UTF8.GetString(bytes));
        }
        finally
        {
            CredFree(handle);
        }
    }

    /// <summary>資格情報を消す。</summary>
    public static bool Delete(string target) => CredDeleteW(target, CredTypeGeneric, 0);

    /// <summary>資格情報があるか。</summary>
    public static bool Exists(string target) => Read(target) is not null;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)] public string TargetName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        [MarshalAs(UnmanagedType.LPWStr)] public string? TargetAlias;
        [MarshalAs(UnmanagedType.LPWStr)] public string UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);
}
