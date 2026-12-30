using System.Security.Cryptography.X509Certificates;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.WinTrust;

namespace PhoneWebcam.Core.Platform;

/// <summary>Tells who has signed a program. Nothing that was downloaded may run without this.</summary>
internal static unsafe class Publisher
{
    /// <returns>The name in the certificate. Null if the file is not signed, was changed afterwards, or Windows does not trust the signature.</returns>
    public static string? Of(string file)
    {
        fixed (char* path = file)
        {
            var info = new WINTRUST_FILE_INFO { cbStruct = (uint)sizeof(WINTRUST_FILE_INFO), pcwszFilePath = path };
            var data = new WINTRUST_DATA
            {
                cbStruct = (uint)sizeof(WINTRUST_DATA),
                dwUIChoice = WINTRUST_DATA_UICHOICE.WTD_UI_NONE,
                fdwRevocationChecks = WINTRUST_DATA_REVOCATION_CHECKS.WTD_REVOKE_NONE,
                dwUnionChoice = WINTRUST_DATA_UNION_CHOICE.WTD_CHOICE_FILE,
                dwStateAction = WINTRUST_DATA_STATE_ACTION.WTD_STATEACTION_VERIFY,
            };
            data.Anonymous.pFile = &info;
            var action = PInvoke.WINTRUST_ACTION_GENERIC_VERIFY_V2;
            try
            {
                return PInvoke.WinVerifyTrust(HWND.Null, &action, &data) == 0 ? NameIn(data) : null;
            }
            finally
            {
                data.dwStateAction = WINTRUST_DATA_STATE_ACTION.WTD_STATEACTION_CLOSE;
                PInvoke.WinVerifyTrust(HWND.Null, &action, &data);
            }
        }
    }

    private static string? NameIn(in WINTRUST_DATA data)
    {
        var provider = PInvoke.WTHelperProvDataFromStateData(data.hWVTStateData);
        var signer = provider is null ? null : PInvoke.WTHelperGetProvSignerFromChain(provider, 0, false, 0);
        if (signer is null || signer->csCertChain == 0)
        {
            return null;
        }

        using var certificate = new X509Certificate2((nint)signer->pasCertChain[0].pCert);
        return certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
    }
}
