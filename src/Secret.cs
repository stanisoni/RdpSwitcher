using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace RdpSwitcher
{
    static class Secret
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("RdpSwitcher.v1");

        // Пароли шифруются DPAPI: расшифровать их может только эта учётная запись Windows на этом компьютере.
        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(data);
        }

        public static string Unprotect(string encrypted)
        {
            if (string.IsNullOrEmpty(encrypted)) return "";
            try
            {
                byte[] data = ProtectedData.Unprotect(Convert.FromBase64String(encrypted), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch { return ""; }
        }

        // Кладёт пароль в диспетчер учётных данных Windows так же, как галочка «Запомнить» в mstsc.
        public static void SaveRdpCredential(string host, string user, string password)
        {
            string target = "TERMSRV/" + StripPort(host);
            byte[] blob = Encoding.Unicode.GetBytes(password);
            IntPtr blobPtr = Marshal.AllocCoTaskMem(blob.Length);
            try
            {
                Marshal.Copy(blob, 0, blobPtr, blob.Length);
                var cred = new CREDENTIAL
                {
                    Type = CRED_TYPE_DOMAIN_PASSWORD,
                    TargetName = target,
                    UserName = user,
                    CredentialBlob = blobPtr,
                    CredentialBlobSize = (uint)blob.Length,
                    Persist = CRED_PERSIST_LOCAL_MACHINE
                };
                if (!CredWrite(ref cred, 0))
                    throw new InvalidOperationException("Не удалось сохранить учётные данные для " + target +
                        " (код " + Marshal.GetLastWin32Error() + "). Возможно, сохранение паролей RDP запрещено политикой.");
            }
            finally
            {
                for (int i = 0; i < blob.Length; i++) Marshal.WriteByte(blobPtr, i, 0);
                Marshal.FreeCoTaskMem(blobPtr);
            }
        }

        static string StripPort(string host)
        {
            int colon = host.LastIndexOf(':');
            // IPv6 без квадратных скобок не трогаем
            if (colon > 0 && host.IndexOf(':') == colon) return host.Substring(0, colon);
            return host;
        }

        const uint CRED_TYPE_DOMAIN_PASSWORD = 2;
        const uint CRED_PERSIST_LOCAL_MACHINE = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDENTIAL
        {
            public uint Flags;
            public uint Type;
            public string TargetName;
            public string Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredWrite(ref CREDENTIAL credential, uint flags);
    }
}
