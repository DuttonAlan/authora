# Persist Data Protection keys

Authora uses ASP.NET Core Data Protection to encrypt the antiforgery tokens of its forms, the cookies of the admin interface, which hold the administrator's Access and Refresh Token, the private signing keys, the secrets of the Users' authenticator apps, and the Client Secrets of external identity providers. This guide shows how to store its keys durably and encrypted.

Outside `Development`, Authora does not start without a directory for these keys (`Authora:DataProtection:KeysPath`); the container image sets one, where you mount a volume. If the keys were lost, all administrators would be signed out, every authenticator app would be unusable (Users then need a recovery code or an administrator's reset), every identity provider would fail until its Client Secret is set again, and Authora would replace its signing key. With several instances that do not share the keys, a cookie set by one instance cannot be read by another.

## 1. Create a certificate

The certificate encrypts the keys at rest. Create a self-signed one; it is only used for encryption, so nobody needs to trust it:

```sh
openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=Authora Data Protection" \
  -keyout dp.key -out dp.crt
openssl pkcs12 -export -inkey dp.key -in dp.crt -out data-protection.pfx
rm dp.key
```

`openssl pkcs12` asks for a password for the `.pfx` file.

## 2. Provide a shared directory

Give every instance the same directory for the keys, e.g. a volume or a network file system. The container image creates `/var/lib/authora/keys`, owned by its user, for this purpose. Restrict the directory to the user that runs Authora.

## 3. Configure Authora

```sh
Authora__DataProtection__KeysPath=/var/lib/authora/keys
Authora__DataProtection__CertificatePath=/run/secrets/authora-data-protection.pfx
Authora__DataProtection__CertificatePassword=…
```

Mount the `.pfx` file as a secret and pass the password like your other secrets. Every instance needs the same certificate.

Authora does not start if the certificate cannot be loaded with its private key, if the password is wrong, or if `CertificatePath` is set without `KeysPath`.

## Things to know

- **Never delete files from the key directory.** Data Protection keeps retired keys to decrypt what they once encrypted, and the secret of an authenticator app is kept for as long as the User keeps the app.
- **Set the certificate before Users set up authenticator apps.** It only encrypts keys created after it was set; older keys stay in the directory in plain text. Without a certificate, all keys are in plain text, and whoever can read them can decrypt what they protect.
- **Keep the certificate for as long as you keep the keys.** Authora cannot read keys with a previous certificate, so replacing it has the same effect as losing the keys. A long validity, as in step 1, avoids a forced replacement.
- **Back up** the directory and the certificate with its password, but not together with the database backup: together they decrypt every secret in the database. See [Back up and restore](back-up-and-restore.md).
- **If the keys are lost anyway**, Authora logs event 16009 for every User who tries a code of their app. They sign in with a recovery code and set the app up again, or an administrator resets their multi-factor authentication.
