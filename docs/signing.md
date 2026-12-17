# Signing a Windows release

Version 1.1.0 is unsigned. The workflow below is for future releases. A checksum verifies file integrity. Authenticode also identifies the publisher.

1. Obtain a publicly trusted code signing certificate from a certificate authority. Follow its identity verification and key protection requirements. This script supports a key available through the Windows personal certificate store, including compatible hardware providers. Cloud-only services requiring a custom signing client need a separate integration.
2. Install Windows SDK SignTool. Use a clean checkout of the intended release commit on a trusted Windows desktop. Verify the publisher and certificate thumbprint in the certificate manager. Keep private keys and PINs out of source control and command lines.
3. In Windows PowerShell, run the following from the project root. Supply the provider's HTTPS RFC 3161 timestamp URL. Use `-StoreLocation LocalMachine` if the certificate is in the computer store.

```powershell
Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Select-Object Subject, Thumbprint, NotAfter, HasPrivateKey
$thumbprint = Read-Host 'Certificate thumbprint'
$timestamp = Read-Host 'HTTPS timestamp URL'
.\scripts\Sign-Release.ps1 -Thumbprint $thumbprint -TimestampUrl $timestamp
```

The script checks the certificate, rebuilds and tests the app, then signs a staged copy with SHA-256. The SHA-1 thumbprint only selects the certificate. Both the file and timestamp digests use SHA-256. SignTool and PowerShell verify the signature, timestamp and expected signer before the script writes the checksum. An existing output folder stops the run.

Publish only the EXE and SHA256SUMS.txt from the newly created `artifacts\signed-<version>\` directory. The build in the parent folder remains unsigned. Download the published EXE again, check its hash, run `Get-AuthenticodeSignature` and confirm the expected publisher. Keep previous releases intact. A valid signature does not guarantee immediate SmartScreen reputation.

[SignTool reference](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool) · [SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)

## 中文说明

v1.1.0 尚未签名。取得受信任的代码签名证书后，在装有 Windows SDK 的电脑上按上方步骤输入证书指纹和服务商的 HTTPS 时间戳地址。脚本会构建、测试、签名、验证时间戳和发布者，再生成 SHA-256。仅发布本次新生成的 `artifacts\signed-<版本号>\` 内的两个文件。请勿上传私钥或密码。
