
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace NetScope.Cli.Security;

public sealed class WindowsCredentialTokenStore : ITokenStore
{
    private const string CredentialTarget = "NetScope:AccessToken";

    private const uint CredentialTypeGeneric = 1;
    private const uint CredentialPersistLocalMachine = 2;

    private const int ErrorNotFound = 1168;
    private const int MaxCredentialBlobSize = 2560;

    public Task<string?> GetAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!CredRead(
                CredentialTarget,
                CredentialTypeGeneric,
                0,
                out var credentialPointer))
        {
            var error = Marshal.GetLastWin32Error();

            if (error == ErrorNotFound)
            {
                return Task.FromResult<string?>(null);
            }

            throw new Win32Exception(error);
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(
                credentialPointer);

            if (credential.CredentialBlob == IntPtr.Zero ||
                credential.CredentialBlobSize == 0)
            {
                return Task.FromResult<string?>(null);
            }

            var tokenLength = checked((int)credential.CredentialBlobSize);

            if (tokenLength > MaxCredentialBlobSize)
            {
                throw new InvalidOperationException(
                    "Stored credential exceeds the Windows Credential Manager size limit.");
            }

            var token = Marshal.PtrToStringUni(
                credential.CredentialBlob,
                tokenLength / sizeof(char));

            return Task.FromResult<string?>(token);
        }
        finally
        {
            CredFree(credentialPointer);
        }
    }

    public Task SetAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        cancellationToken.ThrowIfCancellationRequested();

        var tokenSize = Encoding.Unicode.GetByteCount(token);

        if (tokenSize > MaxCredentialBlobSize)
        {
            throw new ArgumentException(
                $"Token exceeds the Windows Credential Manager limit of {MaxCredentialBlobSize} bytes.",
                nameof(token));
        }

        var targetNamePointer = IntPtr.Zero;
        var userNamePointer = IntPtr.Zero;
        var credentialBlobPointer = IntPtr.Zero;

        try
        {
            targetNamePointer = Marshal.StringToHGlobalUni(CredentialTarget);
            userNamePointer = Marshal.StringToHGlobalUni("NetScope");
            credentialBlobPointer = Marshal.StringToHGlobalUni(token);

            var credential = new NativeCredential
            {
                Type = CredentialTypeGeneric,
                TargetName = targetNamePointer,
                CredentialBlob = credentialBlobPointer,
                CredentialBlobSize = checked((uint)tokenSize),
                Persist = CredentialPersistLocalMachine,
                UserName = userNamePointer
            };

            if (!CredWrite(ref credential, 0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            return Task.CompletedTask;
        }
        finally
        {
            if (credentialBlobPointer != IntPtr.Zero)
            {
                // Clear the unmanaged copy of the token before releasing it.
                Marshal.Copy(
                    new byte[tokenSize + sizeof(char)],
                    0,
                    credentialBlobPointer,
                    tokenSize + sizeof(char));

                Marshal.FreeHGlobal(credentialBlobPointer);
            }

            if (targetNamePointer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(targetNamePointer);
            }

            if (userNamePointer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(userNamePointer);
            }
        }
    }

    public Task DeleteAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!CredDelete(CredentialTarget, CredentialTypeGeneric, 0))
        {
            var error = Marshal.GetLastWin32Error();

            if (error != ErrorNotFound)
            {
                throw new Win32Exception(error);
            }
        }

        return Task.CompletedTask;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

#pragma warning disable SYSLIB1054 // NativeCredential requires runtime structure marshalling.

    [DllImport(
        "Advapi32.dll",
        EntryPoint = "CredReadW",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(
        string target,
        uint type,
        uint flags,
        out IntPtr credential);

    [DllImport(
        "Advapi32.dll",
        EntryPoint = "CredWriteW",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWrite(
        ref NativeCredential credential,
        uint flags);

    [DllImport(
        "Advapi32.dll",
        EntryPoint = "CredDeleteW",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredDelete(
        string target,
        uint type,
        uint flags);

    [DllImport("Advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

#pragma warning restore SYSLIB1054
}
