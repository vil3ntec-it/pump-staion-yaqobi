# Windows update signing

A manifest signature is mandatory. Both signing methods use the same pinned P-256 public key, SHA-256 and a raw 64-byte P1363 signature. This covers the six release downloads via SHA256SUMS.txt. It does not replace Windows Authenticode. Never commit a private key. The public UPDATE_PUBLIC_KEY variable takes precedence over the default in build-native.yml. Do not change that identity on a deployed installation without a migration plan.

## Signing from Windows

When UPDATE_SIGNING_KEY is absent the main build waits up to 33 minutes for a detached signature. Verify the Actions run is build-native.yml on the reviewed main commit. Read the full digest from its manifest-ATTEMPT-DIGEST artifact name over the authenticated Actions connection. Do not trust a digest supplied by a third party or the response branch. Check the parent of update-signing/RUN-ATTEMPT is exactly that main commit and the only change is _update/SHA256SUMS.txt. Read that file as raw bytes without newline conversion. Never execute code from this branch.

From a trusted checkout run PowerShell 7 under the Windows account that holds the signing key.

```powershell
$signature = & ./tools/scale-audit/sign-update.ps1 -Manifest $file -ExpectedSha256 $digest -KeyFile $protectedFile -PublicKey $pinnedSpki
```

Commit only the returned base64 text to _update/signature.b64 on the request branch, as a single direct child of the request commit. Do not merge this branch. The runner verifies the result against its own original bytes before publishing. If the signer misses the deadline, rerun the build and check its new digest. Never reuse an earlier response.

The local signer uses a CurrentUser DPAPI-protected PKCS#8 file. A copy of that file alone is not portable. Preserve the Windows profile and arrange separately protected recovery of the same key before migrating or reinstalling the signing machine. Never send private key material in chat or logs.

## Fully automated builds

An administrator can provision the matching private PEM in GitHub Actions as UPDATE_SIGNING_KEY using a trusted secret manager. This skips the request step. A mismatched key fails closed. Run `pwsh -NoProfile -File tools/scale-audit/signing.ps1` for synthetic tests without production credentials.
