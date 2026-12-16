# The access model

Authora answers two different questions, and it uses different objects for each:

1. **Which application may act for which user, and how far?** This is OAuth: *Clients*, *Scopes* and *Grants*.
2. **Who may administer Authora itself?** This is the *admin role* of a User.

Keeping the two apart is the most important thing to understand about Authora's model.

## Users

A *User* is a person who signs in, by default with an Email and a password. The [sign-in policy](../how-to/configure-sign-in.md) can also allow a code by email or a passkey, and Users can link an account at an external identity provider. A User has a fixed Id (`sub` in tokens), which never changes, even if the Email does. Applications should recognize users by this Id.

A User can come into existence in three ways: an administrator creates them (by inviting them by email, or with an initial password), they register themselves on the sign-in page while [self-registration](../how-to/allow-self-registration.md) is on, or they sign up on their first sign-in through an identity provider that allows it (just-in-time provisioning). A self-registered User exists only once they opened the link sent to their Email, so their Email is verified; they get no admin role, API Roles or Groups. Signed-up Users have no password until they set one, a verified Email from the provider, and the provider's default Groups. An account at a provider is never attached to an existing User just because the Emails match: the person must sign in to that User with its existing methods first, see [Security model](security-model.md#an-email-never-links-an-account). Users cannot remove a linked account that is their last way to sign in, so they cannot lock themselves out.

A User is active, deactivated (cannot sign in until an administrator activates them again) or deleted. Deleting cannot be undone: the User can never sign in again and their Email is free for a new User. The record itself is kept, so the audit log still makes sense.

## Clients, Scopes and Grants: access for applications

A *Client* is an application registered at Authora. It is either:

- **Confidential:** runs on a server and can keep a Secret, e.g. a web application's backend or an API.
- **Public:** runs on the user's device and cannot keep a Secret, e.g. a single-page app, mobile or desktop app. It proves itself with PKCE only.

A *Scope* names a kind of access, e.g. `orders.read`, or a set of identity claims, e.g. `profile`. An administrator decides which Scopes each Client may request (*allowed Scopes*). The user then approves the request on the consent screen.

Authora remembers the approval as the user's *Consent* for the Client: the Scopes this User allowed this Client. While a Client requests only Scopes the Consent contains, the user is not asked again; a request for a further Scope shows the consent screen, and approving it adds the Scope. A Consent lasts until the user withdraws it under *Connected applications* (`/account/consents`) or an administrator revokes it. Deleting a Scope removes it from every Consent, so a new Scope that reuses the Name is asked for again.

Each sign-in through the Client creates a *Grant*: the family of tokens the Client gets from that sign-in, so they can be revoked together. A Grant ends; the Consent stays. Revoking a Consent also revokes the Grants of that User for that Client, so the Client loses access right away instead of keeping it until its Refresh Token expires. See [Tokens, Grants and Sessions](tokens-and-sessions.md).

An API (resource server) is also registered as a Confidential Client and *serves* the Scopes it protects. It can only introspect tokens that are meant for it and contain a Scope it serves, and sees only those Scopes.

Which APIs a token is meant for is its *audience* ([RFC 8707](https://www.rfc-editor.org/rfc/rfc8707)). An API that has a *Resource Identifier*, e.g. `https://orders.example.com`, can be named with the `resource` parameter: the token is then meant only for the named APIs and keeps only the Scopes they serve. Authora itself is the resource `{Issuer}/api` and serves the System Scopes for the admin API and UserInfo, which accept only tokens meant for Authora. A token requested without `resource` is meant for every Client that served one of its Scopes when it was issued (and for Authora if it has a System Scope), so applications that never send `resource` keep working; an API can opt out of this with *Require the resource parameter*. The audience is stored as Client Ids, so changing a Resource Identifier does not affect existing tokens, and serving a Scope later does not reveal tokens issued before.

Named resources narrow a token; they never widen it. Consent is still about Scopes: an application cannot get a Scope the User did not approve by naming another API, and a token request can only name APIs that the authorization request named, if it named any.

A Confidential Client can also act for itself, without any user, if an administrator allows it the Grant Type *Client Credentials*: a backend service then gets a token with the Scopes it is allowed, and its Grant has no User. Such tokens never carry a user's identity (no `openid`, no UserInfo) and never reach the admin API. See [Protect an API](../how-to/protect-an-api.md#call-the-api-from-a-backend-service).

So for applications, Authora decides **who the user is** and **which Scopes the application holds**. What the user may do inside the application, e.g. which orders they may see, is the application's decision, based on the User Id, or on the API Roles and Groups Authora releases to it, see [API Roles and released Groups](#api-roles-and-released-groups-authorization-for-applications).

## Admin roles: access to Authora

A User has one *admin role* or none:

- **Viewer**: sees everything in the admin interface and the admin API, including the audit log, but changes nothing.
- **Administrator**: can do everything.
- **none**: the User signs in to your applications and manages their own account, but has no access to the administration.

The roles are fixed, and an administrator gives them to each User directly; Groups do not give one. Two roles are easy to understand and to check: whoever is not an administrator cannot change anything, so nobody can turn a small right into a bigger one. Authora refuses to remove the last administrator who can sign in, so nobody can lock everyone out.

**The admin role is never put into tokens and never passed to applications.** It only decides what a User may do through the admin API, which checks it on every request. Releasing it would mix administrative rights with application rights, tell every application who the administrators are, and keep rights in tokens after they are removed.

### API Roles and released Groups: authorization for applications

Applications that want Authora to manage their own roles get two things that are separate from the admin role:

- **API Roles.** An API (a Client with a Resource Identifier) defines its own Roles, e.g. `manager` and `viewer` for the Orders API, on its page in the admin interface or with `POST /api/clients/{id}/api-roles`. They are assigned to Users and Groups, and a User's effective API Roles are the direct ones plus those of their Groups. They are released as the claim `roles` **only in Access Tokens meant for that API**: the Orders API never learns which Billing API Roles a User has. They give no access to the admin API, and only an administrator can define and assign them.
- **Released Groups.** A Group marked *Released to applications* has its Name in the claim `groups` for Clients granted the System Scope `groups`, which is allowed per Client and approved on the consent screen like `profile` or `email`. Groups that only organize administration stay internal, because releasing is off by default.

When the claims are read matters:

| Where | `roles` | `groups` |
|---|---|---|
| Introspection of an opaque Access Token | Live, for the calling API if it is in the audience | Live, if the Grant has `groups` |
| JWT Access Token | When the token is issued | When the token is issued, if the Grant has `groups` |
| ID Token | Never | When the token is issued, if `groups` was granted |
| UserInfo | Never | Live, if the Access Token has `groups` |

So a change to an assignment reaches APIs that introspect at once, and JWTs and ID Tokens when they are renewed. Tokens a Client obtains for itself (`client_credentials`) have no User and carry neither claim, and a deactivated or deleted User has none. The exact claims are in [OpenID Connect](../reference/openid-connect.md#groups) and [OAuth endpoints](../reference/oauth-endpoints.md#introspection).

## How the two meet: `authora.admin`

The admin API is protected by both models at once:

1. The request needs an Access Token with the Scope `authora.admin`, issued to a Client that is allowed that Scope. This is the OAuth side: *this application may manage Authora on this User's behalf.*
2. The User behind the token needs an admin role that allows the request: Viewer to read, Administrator to change. This is the side of the User: *this User may do this.*

Neither is enough on its own. A Client allowed `authora.admin` can do nothing for a User without an admin role, and an administrator cannot use an application that is not allowed `authora.admin`.

## First-party and third-party Clients

By default, a Client is *third-party*: the user is asked for consent the first time and whenever it requests a Scope the user has not approved yet. An administrator can mark a Client as *first-party*, for applications run by the same organization as Authora, like the admin interface. First-party Clients skip the consent screen. Because that is powerful, it locks the Client's Redirect URIs and Scopes; see [Security model](security-model.md#first-party-clients).
