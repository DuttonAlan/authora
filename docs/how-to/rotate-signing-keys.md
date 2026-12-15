# Rotate signing keys

Authora signs ID Tokens, Logout Tokens and [JWT Access Tokens](validate-jwt-access-tokens.md) with an RSA key. It generates its keys itself, publishes them, rotates them on a schedule and retires them, without a restart and without breaking tokens already issued. This guide explains the schedule and shows how to rotate early, what to do if a key is compromised, and how to upgrade from a version that used key files.

Opaque Access Tokens and Refresh Tokens are not signed, so rotating keys never affects them.

## How the rotation works

The keys are stored in the database (`auth.signing_keys`), so every instance uses the same set. Their private parts are encrypted with the [Data Protection keys](persist-data-protection-keys.md), so a copy of the database alone cannot forge tokens. Outside `Development`, Authora only starts if `Authora:DataProtection:KeysPath` is set: keys in the home directory of a container are lost on a restart, and with them every signing key.

Each key goes through these states:

1. **Next:** published in the JWKS, but not signing yet, for at least `Authora:Oidc:AutomaticKeys:PublishLead` (default 2 days). Every Client that caches the JWKS (up to one hour) knows the key before the first token signed with it arrives.
2. **Active:** the one key that signs, for `Authora:Oidc:AutomaticKeys:RotationInterval` (default 90 days).
3. **Retired:** no longer signs, but stays published for `Authora:Oidc:AutomaticKeys:RetainFor` (default 2 days, at least the longest token lifetime plus one hour), so tokens it signed can still be verified.
4. **Removed:** no longer published; its private key is deleted. The row with the public key stays for the audit trail until the [cleanup](../reference/configuration.md#cleanup) deletes it after `Authora:Cleanup:AuditRetention`.

Every instance runs the maintenance every `Authora:Oidc:KeyReloadInterval` (default 1 minute) under a database lock, so only one changes the keys at a time: it creates the first key (active at once), creates a next key once the rotation is due within the publish lead, records the promotion when the next key's time has come, and removes retired keys after the retention. Every instance then reads the keys again, so a new active key reaches all of them within one interval; since the key was published days before, an instance that still signs with the previous key for a moment is harmless.

The keys and their schedule are shown in the admin interface under **Settings** → **Signing keys** and by `GET /api/signing-keys`. Every change is recorded in the audit log (`signing-key.created`, `signing-key.activated`, `signing-key.retired`, `signing-key.removed`, `signing-key.revoked`) and logged (events 25001 – 25016). The health check `signing-keys` is `Degraded` if no next key was published although the rotation is due, and `Unhealthy` if the instance cannot decrypt the active key.

## Rotate now

**Rotate now** in the admin interface, or `POST /api/signing-keys/rotate` (Permission `signing-keys.rotate`), creates a next key at once. It signs after the publish lead, like a scheduled one; until then nothing changes for Clients. Only one next key can wait at a time.

## Revoke a compromised key

1. **Revoke** the key in the admin interface, or with `POST /api/signing-keys/{id}/revoke`. It leaves the JWKS at once and its private key is deleted. If it was the active key, the next key signs from now on, or a new one if there is none, without a lead time. Other instances switch within `KeyReloadInterval`.
2. Tokens signed with the revoked key fail verification as soon as Clients and APIs refresh the JWKS, within at most one hour. Until then, Clients that cached the JWKS also reject the new tokens, unless they fetch it again when they see an unknown `kid`. Tell the operators of Clients and APIs that may still accept forged tokens in the meantime. A forged JWT Access Token is not stored at Authora, so APIs that also introspect tokens reject it at once.
3. If forged ID Tokens may have been accepted, sign all Users out: **Users** → User → **Sign out everywhere**, or `POST /api/users/{id}/revoke-sessions` for each User.

If the private key leaked together with the Data Protection keys, replace those too: every other secret they encrypt is exposed as well.

## Lost Data Protection keys

Without the Data Protection keys that encrypted them, the stored signing keys cannot be decrypted. The health check reports `Unhealthy` and events 25012 and 25006 are logged; an hour after the active key was created, Authora generates a new key that is active at once (reason `Recovery` in the audit log), and every Client has to fetch the JWKS again. Unlike lost secrets of authenticator apps, this is recoverable without anyone's help. If only some instances cannot decrypt the keys, their Data Protection keys differ: give every instance the same `Authora:DataProtection:KeysPath` and certificate.

## Switch from a key file

Up to version 0.6, the signing key could be a PEM file at `Authora:Oidc:SigningKeyPath`. That setting is gone, and Authora does not start while it is set. When you upgrade:

1. Make sure `Authora:DataProtection:KeysPath` is set, shared by all instances and backed up. The container image sets it to `/var/lib/authora/keys`; mount a volume there.
2. Remove `SigningKeyPath` and `KeyManagement`, and list the key file in `AdditionalKeyPaths` instead. Its key is then still published, but no longer signs. A file with only the public key is enough:

   ```sh
   openssl pkey -in signing-key.pem -pubout -out signing-key.pub.pem
   ```

   ```json
   "Oidc": {
     "AdditionalKeyPaths": [ "/run/secrets/signing-key.pub.pem" ]
   }
   ```

3. Start the new version. The first instance generates a key that signs at once; tokens signed with the key file are still accepted. A Client that cached the JWKS in the last hour does not know the new key yet and fetches the JWKS again when it sees the unknown `kid`; Clients that do not do this reject new tokens for up to an hour.
4. **Wait** at least the longest lifetime of a token the old key signed: `IdTokenLifetime` (default 5 minutes), and, if any API receives JWT Access Tokens, the longest **Maximum JWT Access Token lifetime** of those APIs (default 15 minutes, at most 1 day). Then remove the file from `AdditionalKeyPaths` and delete it.

If you already used `KeyManagement` set to `Automatic`, only remove that setting; it has no effect any more.

The files of `AdditionalKeyPaths` are read again every `KeyReloadInterval`. If one cannot be loaded, the previously loaded keys stay published, event 25016 is logged and the health check `signing-keys` is `Degraded`.

## Related

- [OpenID Connect reference: signing keys](../reference/openid-connect.md#signing-keys-and-jwks)
- [Configuration: `Authora:Oidc`](../reference/configuration.md#openid-connect)
