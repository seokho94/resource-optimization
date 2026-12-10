using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32.SafeHandles;
using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Cryptography;
using Windows.Win32.Security.Cryptography.Catalog;
using Windows.Win32.Security.WinTrust;

namespace Nimbus.Platform.Windows.Trust;

/// <summary>
/// WinVerifyTrust로 다른 파일의 서명(게시자)을 조회한다. 시작 프로그램 게시자 표시용(F-06·F-07)이며
/// 이 앱 자신의 바이너리 신뢰 판단에는 쓰지 않는다. 설계: docs/design/decisions/adr-001-unsigned-trust-model.md 2장 4항.
/// 내장 서명이 없으면 카탈로그 서명(시스템 파일 대부분)을 조회한다. 폐기 확인은 하지 않는다(오프라인·속도).
/// </summary>
public sealed unsafe class WinVerifyTrustInspector : ISignatureInspector
{
    private const int NoSignature = unchecked((int)0x800B0100);        // TRUST_E_NOSIGNATURE
    private const int SubjectFormUnknown = unchecked((int)0x800B0003); // TRUST_E_SUBJECT_FORM_UNKNOWN
    private const int ProviderUnknown = unchecked((int)0x800B0001);    // TRUST_E_PROVIDER_UNKNOWN
    private const int SubjectNotTrusted = unchecked((int)0x800B0004);  // TRUST_E_SUBJECT_NOT_TRUSTED

    public SignatureInfo GetSigner(string fullPath)
    {
        SafeFileHandle file;
        try
        {
            file = File.OpenHandle(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new SignatureInfo(SignatureStatus.Invalid, null, null, null, false, e.HResult);
        }

        using (file)
        {
            SignatureInfo embedded = VerifyEmbedded(fullPath, file);
            if (embedded.Status == SignatureStatus.Signed || !IsNoEmbeddedSignature(embedded.ErrorCode))
                return embedded;

            return VerifyCatalog(file) ?? new SignatureInfo(SignatureStatus.Unsigned, null, null, null, false, embedded.ErrorCode);
        }
    }

    private static bool IsNoEmbeddedSignature(int error) =>
        error is NoSignature or SubjectFormUnknown or ProviderUnknown or SubjectNotTrusted;

    private static SignatureInfo VerifyEmbedded(string path, SafeFileHandle file)
    {
        fixed (char* pPath = path)
        {
            WINTRUST_FILE_INFO fileInfo = default;
            fileInfo.cbStruct = (uint)sizeof(WINTRUST_FILE_INFO);
            fileInfo.pcwszFilePath = new PCWSTR(pPath);
            fileInfo.hFile = new HANDLE(file.DangerousGetHandle());

            WINTRUST_DATA data = CreateData();
            data.dwUnionChoice = WINTRUST_DATA_UNION_CHOICE.WTD_CHOICE_FILE;
            data.Anonymous.pFile = &fileInfo;

            return Run(ref data, isCatalog: false);
        }
    }

    private static SignatureInfo? VerifyCatalog(SafeFileHandle file)
    {
        // 카탈로그 해시는 SHA-256(현대) 우선, 없으면 기본(SHA-1)을 시도한다.
        foreach (string? algorithm in new[] { "SHA256", null })
        {
            if (TryVerifyCatalog(file, algorithm) is { } result)
                return result;
        }
        return null;
    }

    private static SignatureInfo? TryVerifyCatalog(SafeFileHandle file, string? algorithm)
    {
        nint admin;
        bool acquired;
        fixed (char* pAlgorithm = algorithm)
        {
            acquired = PInvoke.CryptCATAdminAcquireContext2(&admin, null, algorithm is null ? default : new PCWSTR(pAlgorithm), null, 0);
        }
        if (!acquired)
            return null;

        try
        {
            HANDLE fileHandle = new(file.DangerousGetHandle());
            uint hashSize = 0;
            PInvoke.CryptCATAdminCalcHashFromFileHandle2(admin, fileHandle, &hashSize, null, 0);
            if (hashSize == 0)
                return null;

            byte[] hash = new byte[hashSize];
            fixed (byte* pHash = hash)
            {
                if (!PInvoke.CryptCATAdminCalcHashFromFileHandle2(admin, fileHandle, &hashSize, pHash, 0))
                    return null;

                string memberTag = Convert.ToHexString(hash.AsSpan(0, (int)hashSize));
                nint catalogContext = PInvoke.CryptCATAdminEnumCatalogFromHash(admin, pHash, hashSize, 0, null);
                if (catalogContext == 0)
                    return null;

                try
                {
                    CATALOG_INFO catalogInfo = default;
                    catalogInfo.cbStruct = (uint)sizeof(CATALOG_INFO);
                    if (!PInvoke.CryptCATCatalogInfoFromContext(catalogContext, ref catalogInfo, 0))
                        return null;

                    fixed (char* pCatalog = catalogInfo.wszCatalogFile.AsSpan())
                    fixed (char* pTag = memberTag)
                    {
                        WINTRUST_CATALOG_INFO catalog = default;
                        catalog.cbStruct = (uint)sizeof(WINTRUST_CATALOG_INFO);
                        catalog.pcwszCatalogFilePath = new PCWSTR(pCatalog);
                        catalog.pcwszMemberTag = new PCWSTR(pTag);
                        catalog.pcwszMemberFilePath = default;
                        catalog.hMemberFile = fileHandle;
                        catalog.pbCalculatedFileHash = pHash;
                        catalog.cbCalculatedFileHash = hashSize;
                        catalog.hCatAdmin = admin;

                        WINTRUST_DATA data = CreateData();
                        data.dwUnionChoice = WINTRUST_DATA_UNION_CHOICE.WTD_CHOICE_CATALOG;
                        data.Anonymous.pCatalog = &catalog;

                        return Run(ref data, isCatalog: true);
                    }
                }
                finally
                {
                    PInvoke.CryptCATAdminReleaseCatalogContext(admin, catalogContext, 0);
                }
            }
        }
        finally
        {
            PInvoke.CryptCATAdminReleaseContext(admin, 0);
        }
    }

    private static WINTRUST_DATA CreateData()
    {
        WINTRUST_DATA data = default;
        data.cbStruct = (uint)sizeof(WINTRUST_DATA);
        data.dwUIChoice = WINTRUST_DATA_UICHOICE.WTD_UI_NONE;
        data.fdwRevocationChecks = WINTRUST_DATA_REVOCATION_CHECKS.WTD_REVOKE_NONE;
        data.dwStateAction = WINTRUST_DATA_STATE_ACTION.WTD_STATEACTION_VERIFY;
        data.dwProvFlags = WINTRUST_DATA_PROVIDER_FLAGS.WTD_CACHE_ONLY_URL_RETRIEVAL | WINTRUST_DATA_PROVIDER_FLAGS.WTD_REVOCATION_CHECK_NONE;
        return data;
    }

    private static SignatureInfo Run(ref WINTRUST_DATA data, bool isCatalog)
    {
        Guid action = PInvoke.WINTRUST_ACTION_GENERIC_VERIFY_V2;
        HWND noUi = new((nint)(-1)); // INVALID_HANDLE_VALUE: UI 없음
        int rc;
        fixed (WINTRUST_DATA* pData = &data)
        {
            rc = PInvoke.WinVerifyTrust(noUi, &action, pData);

            X509Certificate2? cert = null;
            try
            {
                cert = TryReadSignerCertificate(pData->hWVTStateData);
            }
            finally
            {
                pData->dwStateAction = WINTRUST_DATA_STATE_ACTION.WTD_STATEACTION_CLOSE;
                PInvoke.WinVerifyTrust(noUi, &action, pData);
            }

            using (cert)
            {
                SignatureStatus status = rc == 0 ? SignatureStatus.Signed : SignatureStatus.Invalid;
                if (cert is null && rc != 0)
                    return new SignatureInfo(status, null, null, null, isCatalog, rc);
                return new SignatureInfo(
                    status,
                    cert?.Subject,
                    cert?.GetNameInfo(X509NameType.SimpleName, false),
                    cert?.Thumbprint,
                    isCatalog,
                    rc);
            }
        }
    }

    private static X509Certificate2? TryReadSignerCertificate(HANDLE state)
    {
        if (state.IsNull)
            return null;

        CRYPT_PROVIDER_DATA* provider = PInvoke.WTHelperProvDataFromStateData(state);
        if (provider is null)
            return null;

        CRYPT_PROVIDER_SGNR* signer = PInvoke.WTHelperGetProvSignerFromChain(provider, 0, false, 0);
        if (signer is null)
            return null;

        CRYPT_PROVIDER_CERT* leaf = PInvoke.WTHelperGetProvCertFromChain(signer, 0);
        if (leaf is null || leaf->pCert is null)
            return null;

        return new X509Certificate2((nint)leaf->pCert);
    }
}
