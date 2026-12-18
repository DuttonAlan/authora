# Example: sign in to an ASP.NET Core app

A small web app whose users sign in with Authora. Everything it needs is in [`Program.cs`](Program.cs).

**Before you start:** run Authora on your computer as described in [Getting started](../../docs/tutorials/getting-started.md), and install the [.NET 10 SDK](https://dotnet.microsoft.com/download).

## 1. Register the app

In the [admin interface](https://localhost:8443/admin/#/clients), click **New application** and enter:

| Field | Value |
|---|---|
| Name | `Example app` |
| Type | **Web app with a server** |
| Redirect address | `http://127.0.0.1:5005/signin-oidc` |
| **Advanced** → **Addresses after signing out** | `http://127.0.0.1:5005/signout-callback-oidc` |

Authora then shows the **Client Id** and, only once, the **Client Secret**.

## 2. Start the app

In this folder:

```sh
dotnet user-secrets set "Authora:ClientId" "paste-the-client-id"
dotnet user-secrets set "Authora:ClientSecret" "paste-the-client-secret"
dotnet user-secrets set "Authora:TrustedCertificate" "/path/to/your/authora/secrets/tls.crt"
dotnet run
```

The last setting is the certificate that Authora created in the folder of your Compose file. Skip it if you run the `docker-compose.yml` of this repository: the app finds that one itself.

Open <http://127.0.0.1:5005> (not `localhost`, because the redirect address must match exactly) and click **Sign in**. Authora asks once whether the app may see your profile, then the app shows what it knows about you.

## Use it in your own app

Copy the `AddAuthentication` block and change `Authora:Authority` to the address of your Authora. Leave out `AllowCookiesOverHttp` and `TrustCertificate`: with HTTPS and a certificate from a public authority, you need neither.

More settings, a single-page app and troubleshooting: [Connect an application](../../docs/how-to/connect-an-application.md).
