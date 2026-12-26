# Phone approvals and request-only trials

The free trial lasts 14 Sri Lanka calendar days from issuance. Ask the customer to send their Device ID, verify the request, and issue a free trial only when requested. The portal allows one trial per Device ID in its approval ledger. Use the Device ID search to download the original trial or paid license again, including approvals outside the recent list. The customer imports the file into CODGuard LK 1.2.0 or newer and can work offline. At expiry, editing stops and existing records, reports, exports and backups remain accessible. Once payment is confirmed, issue a paid license for the same ID. Importing it preserves the workspace. Trial licenses use a distinct product identifier, so older software cannot interpret them as perpetual licenses.

The Windows owner utility can issue trials immediately and keeps its own approval history. Use one issuing channel for customer trials after the portal launches because the local and cloud approval ledgers are independent. The portal supports manual approvals and does not collect payments.

Keep the encrypted owner approval records and cloud ledger backups private. The desktop records the latest trial date it has seen in Windows-protected local state. Offline expiry relies on that state and the device clock. Remote revocation and live usage tracking are outside this approval flow.

## Azure deployment

1. Create a private-purpose Azure App Service running ASP.NET Core 10. Use HTTPS Only. Use one running instance and a persistent disk such as `/home/data/CODGuard/approvals.sqlite` on Linux App Service. Persist and back up the approval ledger and the ASP.NET Core Data Protection key ring. Restore the prior ledger intact if the app is moved.
2. In Microsoft Entra, register a single-tenant confidential web app. Set the callback to `https://<host>/signin-oidc` and the post-logout callback to `https://<host>/signout-callback-oidc`. Restrict assignment to the owner and enforce MFA through the identity policy available to the tenant. Record the owner's directory object ID, tenant ID and application client ID. Store the application secret through the host's protected configuration. Set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` behind the App Service proxy and verify that login and callback URLs use HTTPS.
3. Create a separate RSA signing key in Azure Key Vault with signing enabled and record its full versioned key URI. Enable the web app's system-assigned managed identity. Grant it sign-only access scoped to the portal key through an appropriate custom role. Obtain the **public** PEM for the exact version. Leave the existing desktop issuer and update signing key on the owner's PC. The website signer receives temporary Vault access through managed identity. [App Service managed identity](https://learn.microsoft.com/en-us/azure/app-service/overview-managed-identity) · [Azure Key Vault keys](https://learn.microsoft.com/en-us/azure/key-vault/keys/about-keys)
4. Configure the following values in App Service. Keep the client secret out of source files, scripts and chat messages.

| Setting | Value |
|---|---|
| `OwnerPortal__TenantId` | Entra tenant ID |
| `OwnerPortal__OwnerObjectId` | The owner's Entra object ID |
| `OwnerPortal__ClientId` | Entra app registration client ID |
| `OwnerPortal__ClientSecret` | Entra app client secret from protected host settings |
| `OwnerPortal__SigningKeyUri` | Full versioned Key Vault signing key URI |
| `OwnerPortal__DatabasePath` | Absolute persistent path to the SQLite ledger |

5. Publish `CODGuard.OwnerPortal` with `dotnet publish CODGuard.OwnerPortal -c Release -o portal-publish` and deploy the output to the web app. Build the desktop with both the existing issuer public key and the portal public PEM using `ReleaseTools/Publish.ps1 -PublicKey <issuer-public.pem> -PortalPublicKey <portal-public.pem>`.
6. On the deployed app, verify an unauthenticated visit redirects to Entra and another account is rejected. Sign in with the permitted account on your phone, issue a trial for a test Device ID, import it into the desktop, then issue its paid upgrade. Verify the trial cannot be reissued and an existing approval can be downloaded. Publish the customer installer only after the production portal key is embedded and this check passes. Preserve the GitHub update signing key and follow the existing signed release process.

## Vercel deployment

The owner portal supports Vercel's Docker container deployment. It uses PostgreSQL for approval history and a password-encrypted RSA private key supplied as Vercel secrets. Create the key pair on the owner's Windows PC, keep the encrypted private key and password private, and embed only its public PEM into customer builds.

1. Create or sign in to a Vercel account. Install the Vercel CLI and Docker Desktop. From this project directory, run `vercel login`, link the CODGuard project with `vercel link`, then deploy a preview using `vercel deploy`. Deploy production with `vercel deploy --prod` after configuring the production environment variables below. Vercel detects the root `Dockerfile` and routes requests to the ASP.NET Core container.
2. Add a PostgreSQL integration from Vercel Marketplace. Set `OwnerPortal__Hosting` to `Vercel` and `OwnerPortal__DatabaseUrl` to the provider's pooled TLS connection string. Keep the database region close to the Vercel function region. Vercel containers have no durable local filesystem, so the SQLite path setting is not used in this mode.
3. Create a separate RSA 3072-bit signing key for the portal with `CODGuard.LicenseGenerator.exe portal-keygen "$env:LOCALAPPDATA\CODGuardPortalVercel"`. The private key is encrypted and the password is protected to the current Windows account. Back up these files securely. Run `portal-copy private` to copy the Base64 encrypted key to the clipboard, paste it into Vercel's `OwnerPortal__SigningPrivateKeyBase64` Secret field, then run `portal-copy password` and paste into `OwnerPortal__SigningKeyPassword`. Keep the key files outside the repository and customer downloads.
4. Register a single-tenant Microsoft Entra confidential web app. Add the redirect URI `https://<your-vercel-domain>/signin-oidc` and sign-out callback `https://<your-vercel-domain>/signout-callback-oidc`. Configure `OwnerPortal__TenantId`, `OwnerPortal__OwnerObjectId`, `OwnerPortal__ClientId`, and `OwnerPortal__ClientSecret` in Vercel. Mark the client secret as a secret. Limit the allowed account to the owner's tenant and object ID, and apply MFA to the owner account.
5. Deploy the portal. Build the Windows customer app with both trusted public keys by passing `-PublicKey <issuer-public.pem> -PortalPublicKey <portal-public.pem>` to `ReleaseTools/Publish.ps1`. The desktop installer must contain the matching portal public key before phone-issued licenses can be imported.
6. On a phone, sign in and test issuing a trial, denying a second trial for the same Device ID, downloading its existing approval, and issuing a paid upgrade. Import both test licenses into a desktop build containing the portal public key. Keep the customer application offline after license import.

Vercel encrypts environment secrets at rest, and the portal needs access to the signing private key at runtime to issue licenses. Treat the Vercel project and its deployment access as owner-only. Back up PostgreSQL using the provider's backup tools. Vercel's Docker functions do not preserve files written to the container, so do not store approval history or the private key in the container filesystem.
