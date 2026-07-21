using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace SwiftSweep.Services
{
    public sealed class SignatureResult
    {
        public bool IsTrusted { get; set; }
        public string Publisher { get; set; }
        public string Error { get; set; }
    }

    public static class SignatureVerifier
    {
        public static SignatureResult Verify(string filePath)
        {
            IntPtr fileInfoPointer = IntPtr.Zero;
            try
            {
                var fileInfo = new WinTrustFileInfo(filePath);
                fileInfoPointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WinTrustFileInfo)));
                Marshal.StructureToPtr(fileInfo, fileInfoPointer, false);
                var data = new WinTrustData(fileInfoPointer);
                Guid action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                uint result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                string publisher = "";
                try { publisher = new X509Certificate2(X509Certificate.CreateFromSignedFile(filePath)).Subject; } catch { }
                return new SignatureResult { IsTrusted = result == 0, Publisher = publisher, Error = result == 0 ? "" : "WinVerifyTrust error 0x" + result.ToString("X8") };
            }
            catch (Exception ex) { return new SignatureResult { IsTrusted = false, Publisher = "", Error = ex.Message }; }
            finally { if (fileInfoPointer != IntPtr.Zero) Marshal.FreeHGlobal(fileInfoPointer); }
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = true, PreserveSig = true)]
        private static extern uint WinVerifyTrust(IntPtr window, ref Guid action, ref WinTrustData data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustFileInfo
        {
            public uint StructSize; public string FilePath; public IntPtr FileHandle; public IntPtr KnownSubject;
            public WinTrustFileInfo(string path) { StructSize = (uint)Marshal.SizeOf(typeof(WinTrustFileInfo)); FilePath = path; FileHandle = IntPtr.Zero; KnownSubject = IntPtr.Zero; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustData
        {
            public uint StructSize; public IntPtr PolicyCallbackData; public IntPtr SipClientData; public uint UiChoice;
            public uint RevocationChecks; public uint UnionChoice; public IntPtr FileInfo; public uint StateAction;
            public IntPtr StateData; public string UrlReference; public uint ProviderFlags; public uint UiContext;
            public WinTrustData(IntPtr fileInfo) { StructSize = (uint)Marshal.SizeOf(typeof(WinTrustData)); PolicyCallbackData = IntPtr.Zero; SipClientData = IntPtr.Zero; UiChoice = 2; RevocationChecks = 0; UnionChoice = 1; FileInfo = fileInfo; StateAction = 0; StateData = IntPtr.Zero; UrlReference = null; ProviderFlags = 0x00001000; UiContext = 0; }
        }
    }
}
