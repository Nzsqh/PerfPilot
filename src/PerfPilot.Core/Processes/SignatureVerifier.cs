using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace PerfPilot.Core.Processes;

/// <summary>
/// Vérifie la signature Authenticode d'un fichier (signature intégrée OU via un catalogue
/// Windows, comme pour la plupart des fichiers système) et extrait le nom du signataire.
/// Aucune vérification de révocation en ligne : l'application fonctionne hors connexion.
/// </summary>
public sealed class SignatureVerifier
{
    private readonly ConcurrentDictionary<(string Path, DateTime Stamp), (SignatureStatus, string?)> _cache = new();

    public (SignatureStatus Status, string? Signer) Verify(string path)
    {
        DateTime stamp;
        try
        {
            stamp = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (SignatureStatus.Unknown, null);
        }

        return _cache.GetOrAdd((path.ToUpperInvariant(), stamp), _ => VerifyCore(path));
    }

    private static (SignatureStatus, string?) VerifyCore(string path)
    {
        var embedded = WinVerifyFile(path);
        if (embedded == 0)
        {
            return (SignatureStatus.Valid, ReadSigner(path));
        }

        var catalog = FindCatalog(path, out var memberTag);
        if (catalog is not null && memberTag is not null)
        {
            var result = WinVerifyCatalog(path, catalog, memberTag);
            if (result == 0)
            {
                return (SignatureStatus.Valid, ReadSigner(catalog));
            }
        }

        // TRUST_E_NOSIGNATURE (0x800B0100) et variantes : fichier non signé.
        return embedded is unchecked((int)0x800B0100) or unchecked((int)0x800B0003) or unchecked((int)0x800B0001)
            ? (SignatureStatus.Unsigned, null)
            : (SignatureStatus.Invalid, null);
    }

    private static string? ReadSigner(string signedFile)
    {
        try
        {
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(signedFile));
            var name = cert.GetNameInfo(X509NameType.SimpleName, false);
            var org = cert.GetNameInfo(X509NameType.DnsName, false);
            var subject = cert.Subject;
            return string.Join(" | ", new[] { name, ExtractOrganization(subject), org }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? ExtractOrganization(string subject)
    {
        foreach (var part in subject.Split(", "))
        {
            if (part.StartsWith("O=", StringComparison.OrdinalIgnoreCase))
            {
                return part[2..].Trim('"');
            }
        }

        return null;
    }

    // ------------------------------------------------------------------ WinVerifyTrust

    private static readonly Guid WintrustActionGenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    private const uint WTD_UI_NONE = 2;
    private const uint WTD_REVOKE_NONE = 0;
    private const uint WTD_CHOICE_FILE = 1;
    private const uint WTD_CHOICE_CATALOG = 2;
    private const uint WTD_STATEACTION_VERIFY = 1;
    private const uint WTD_STATEACTION_CLOSE = 2;
    private const uint WTD_REVOCATION_CHECK_NONE = 0x10;
    private const uint WTD_CACHE_ONLY_URL_RETRIEVAL = 0x1000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_CATALOG_INFO
    {
        public uint cbStruct;
        public uint dwCatalogVersion;
        public string pcwszCatalogFilePath;
        public string pcwszMemberTag;
        public string pcwszMemberFilePath;
        public IntPtr hMemberFile;
        public IntPtr pbCalculatedFileHash;
        public uint cbCalculatedFileHash;
        public IntPtr pcCatalogContext;
        public IntPtr hCatAdmin;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pUnion;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid pgActionID, ref WINTRUST_DATA pWVTData);

    private static int WinVerifyFile(string path)
    {
        var fileInfo = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(), pcwszFilePath = path };
        var pFile = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
        try
        {
            Marshal.StructureToPtr(fileInfo, pFile, false);
            return Verify(pFile, WTD_CHOICE_FILE);
        }
        finally
        {
            Marshal.DestroyStructure<WINTRUST_FILE_INFO>(pFile);
            Marshal.FreeHGlobal(pFile);
        }
    }

    private static int WinVerifyCatalog(string path, string catalogPath, string memberTag)
    {
        var info = new WINTRUST_CATALOG_INFO
        {
            cbStruct = (uint)Marshal.SizeOf<WINTRUST_CATALOG_INFO>(),
            pcwszCatalogFilePath = catalogPath,
            pcwszMemberTag = memberTag,
            pcwszMemberFilePath = path,
        };
        var pInfo = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_CATALOG_INFO>());
        try
        {
            Marshal.StructureToPtr(info, pInfo, false);
            return Verify(pInfo, WTD_CHOICE_CATALOG);
        }
        finally
        {
            Marshal.DestroyStructure<WINTRUST_CATALOG_INFO>(pInfo);
            Marshal.FreeHGlobal(pInfo);
        }
    }

    private static int Verify(IntPtr union, uint choice)
    {
        var action = WintrustActionGenericVerifyV2;
        var data = new WINTRUST_DATA
        {
            cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
            dwUIChoice = WTD_UI_NONE,
            fdwRevocationChecks = WTD_REVOKE_NONE,
            dwUnionChoice = choice,
            pUnion = union,
            dwStateAction = WTD_STATEACTION_VERIFY,
            dwProvFlags = WTD_REVOCATION_CHECK_NONE | WTD_CACHE_ONLY_URL_RETRIEVAL,
        };

        var result = WinVerifyTrust(IntPtr.Zero, ref action, ref data);
        data.dwStateAction = WTD_STATEACTION_CLOSE;
        WinVerifyTrust(IntPtr.Zero, ref action, ref data);
        return result;
    }

    // ------------------------------------------------------------------ Catalogues Windows

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CATALOG_INFO
    {
        public uint cbStruct;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string wszCatalogFile;
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CryptCATAdminAcquireContext2(out IntPtr phCatAdmin, IntPtr pgSubsystem, string pwszHashAlgorithm, IntPtr pStrongHashPolicy, uint dwFlags);

    [DllImport("wintrust.dll", SetLastError = true)]
    private static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr hCatAdmin, IntPtr hFile, ref uint pcbHash, byte[]? pbHash, uint dwFlags);

    [DllImport("wintrust.dll", SetLastError = true)]
    private static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr hCatAdmin, byte[] pbHash, uint cbHash, uint dwFlags, IntPtr phPrevCatInfo);

    [DllImport("wintrust.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptCATCatalogInfoFromContext(IntPtr hCatInfo, ref CATALOG_INFO psCatInfo, uint dwFlags);

    [DllImport("wintrust.dll", SetLastError = true)]
    private static extern bool CryptCATAdminReleaseCatalogContext(IntPtr hCatAdmin, IntPtr hCatInfo, uint dwFlags);

    [DllImport("wintrust.dll", SetLastError = true)]
    private static extern bool CryptCATAdminReleaseContext(IntPtr hCatAdmin, uint dwFlags);

    private static string? FindCatalog(string path, out string? memberTag)
    {
        memberTag = null;
        foreach (var algorithm in new[] { "SHA256", "SHA1" })
        {
            if (!CryptCATAdminAcquireContext2(out var admin, IntPtr.Zero, algorithm, IntPtr.Zero, 0))
            {
                continue;
            }

            try
            {
                using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                uint size = 0;
                CryptCATAdminCalcHashFromFileHandle2(admin, handle.DangerousGetHandle(), ref size, null, 0);
                if (size == 0)
                {
                    continue;
                }

                var hash = new byte[size];
                if (!CryptCATAdminCalcHashFromFileHandle2(admin, handle.DangerousGetHandle(), ref size, hash, 0))
                {
                    continue;
                }

                var catInfo = CryptCATAdminEnumCatalogFromHash(admin, hash, size, 0, IntPtr.Zero);
                if (catInfo == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    var info = new CATALOG_INFO { cbStruct = (uint)Marshal.SizeOf<CATALOG_INFO>() };
                    if (CryptCATCatalogInfoFromContext(catInfo, ref info, 0))
                    {
                        memberTag = Convert.ToHexString(hash);
                        return info.wszCatalogFile;
                    }
                }
                finally
                {
                    CryptCATAdminReleaseCatalogContext(admin, catInfo, 0);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
            finally
            {
                CryptCATAdminReleaseContext(admin, 0);
            }
        }

        return null;
    }
}
