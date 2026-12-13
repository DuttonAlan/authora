<script setup lang="ts">
// What Authora does, as a grid of cards of different sizes. Each shows the thing itself: a screenshot, the code
// that connects an app, the audit chain, a second factor, or how Refresh Tokens catch a replay.
// The illustrations follow the documentation; keep them in sync with the pages they link to.
import { withBase } from 'vitepress'
import Screenshot from './Screenshot.vue'

const chain = [
  { seq: 1041, type: 'user.created', hash: '9c4e…a1f0' },
  { seq: 1042, type: 'user.role-assigned', hash: '3b7d…e52c' },
  { seq: 1043, type: 'account.sign-in', hash: 'f08a…6d19' },
]
</script>

<template>
  <section class="home-section" aria-labelledby="features-heading">
    <div class="home-container">
      <p class="home-eyebrow">What you get</p>
      <h2 id="features-heading" class="home-title">Everything sign-in needs.</h2>
      <p class="home-lead">
        From the first login of a single app to Users, Roles and an audit trail across all of them: the parts of
        identity you would otherwise build yourself.
      </p>

      <div class="bento">
        <article class="home-card tile users">
          <div class="tile-text">
            <h3>Users and access</h3>
            <p>
              Users, Groups and Roles with fine-grained Permissions, in a browser interface and a REST API for
              everything in it.
              <a class="home-more" :href="withBase('/how-to/manage-users-and-access')">Learn more</a>
            </p>
          </div>
          <div class="tile-media">
            <Screenshot
              name="admin-users"
              alt="The list of Users in Authora’s admin interface, with their state and whether a password is set."
              inset
            />
          </div>
        </article>

        <article class="home-card tile signin">
          <div class="tile-text">
            <h3>Your sign-in pages</h3>
            <p>
              Sign-in, consent and account pages in your colours, in English and German, with Google or any other
              OpenID Connect provider.
              <a class="home-more" :href="withBase('/how-to/customize-the-sign-in-pages')">Learn more</a>
            </p>
          </div>
          <div class="mini-signin" aria-hidden="true">
            <span class="mini-button primary">Sign in</span>
            <span class="mini-divider">or</span>
            <span class="mini-button">
              <svg viewBox="0 0 24 24"><circle cx="8" cy="15" r="4" /><path d="M11 12l8-8M16 7l3 3M14 9l2 2" /></svg>
              Sign in with a passkey
            </span>
            <span class="mini-button">
              <svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="9" /><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18" /></svg>
              Sign in with Google
            </span>
            <span class="languages">
              <span class="language active">English</span>
              <span class="language">Deutsch</span>
            </span>
          </div>
        </article>

        <article class="home-card tile apps">
          <div class="tile-text">
            <h3>Works with your library</h3>
            <p>
              Any library that speaks the Authorization Code flow with PKCE connects.
              <a class="home-more" :href="withBase('/how-to/connect-an-application')">Learn more</a>
            </p>
          </div>
          <pre class="code" aria-label="Connecting an ASP.NET Core application to Authora"><code><span class="c-dim">services.AddAuthentication(…)</span>
  .<span class="c-fn">AddCookie</span>()
  .<span class="c-fn">AddOpenIdConnect</span>(o =&gt;
  {
    o.Authority = <span class="c-str">"https://auth.example"</span>;
    o.ClientId = <span class="c-str">"my-app"</span>;
    o.ResponseType = <span class="c-str">"code"</span>;
    o.ResponseMode = <span class="c-str">"query"</span>;
    o.UsePkce = <span class="c-kw">true</span>;
  });</code></pre>
        </article>

        <article class="home-card tile audit">
          <div class="tile-text">
            <h3>An audit log you can prove</h3>
            <p>
              Every event is sealed into a hash chain. Change a row and the chain breaks.
              <a class="home-more" :href="withBase('/explanation/audit-log-integrity')">Learn more</a>
            </p>
          </div>
          <ol class="chain" aria-label="Three linked audit events">
            <li v-for="link in chain" :key="link.seq" class="link">
              <span class="seq">#{{ link.seq }}</span>
              <span class="type">{{ link.type }}</span>
              <span class="hash">{{ link.hash }}</span>
            </li>
          </ol>
          <p class="verified"><span aria-hidden="true">✓</span> Chain verified</p>
        </article>

        <article class="home-card tile mfa">
          <div class="tile-text">
            <h3>Two-step verification</h3>
            <p>
              Authenticator apps and passkeys, with recovery codes. Required for administrators by default, for everyone or per application if you like.
              <a class="home-more" :href="withBase('/how-to/require-multi-factor-authentication')">Learn more</a>
            </p>
          </div>
          <div class="otp" aria-hidden="true">
            <span v-for="(digit, index) in '482913'" :key="index" class="digit">{{ digit }}</span>
          </div>
          <div class="factors" aria-hidden="true">
            <span class="factor">
              <svg viewBox="0 0 24 24"><circle cx="8" cy="15" r="4" /><path d="M11 12l8-8M16 7l3 3M14 9l2 2" /></svg>
              Passkey
            </span>
            <span class="factor">
              <svg viewBox="0 0 24 24"><rect x="6" y="3" width="12" height="18" rx="2" /><path d="M10 17h4" /></svg>
              Authenticator app
            </span>
          </div>
        </article>

        <article class="home-card tile tokens">
          <div class="tile-text">
            <h3>Tokens that catch a replay</h3>
            <p>
              Refresh Tokens rotate on every use. If a used one comes back, Authora cannot tell the app from an
              attacker, so it revokes the whole Grant.
              <a class="home-more" :href="withBase('/explanation/tokens-and-sessions')">Learn more</a>
            </p>
          </div>
          <div class="rotation" aria-hidden="true">
            <span class="token used">Refresh Token 1</span>
            <span class="arrow">→</span>
            <span class="token used">Refresh Token 2</span>
            <span class="arrow">→</span>
            <span class="token active">Refresh Token 3</span>
          </div>
          <div class="replay" aria-hidden="true">
            <span class="token bad">Refresh Token 1, again</span>
            <span class="arrow">→</span>
            <span class="revoked">Grant revoked</span>
          </div>
        </article>
      </div>
    </div>
  </section>
</template>

<style scoped>
.bento {
  display: grid;
  gap: 16px;
  margin-top: 56px;
}

.tile {
  position: relative;
  display: flex;
  flex-direction: column;
  min-width: 0;
}

/* The card's edge is drawn above its content, so nothing inside can cover it. */
.tile::after {
  content: '';
  position: absolute;
  inset: 0;
  border-radius: inherit;
  box-shadow: var(--home-ring);
  pointer-events: none;
}

.tile-text {
  padding: 24px 24px 0;
}

h3 {
  margin: 0 0 6px;
  color: var(--vp-c-text-1);
  font-size: 20px;
  font-weight: 600;
  line-height: 1.3;
}

.tile-text p {
  margin: 0;
  color: var(--vp-c-text-2);
  font-size: 16px;
  line-height: 1.5;
  text-wrap: pretty;
}

/* The screenshot sits in a framed window inside the card's padding, its lower part faded out. */
.tile-media {
  /* Size containment: the frame fills what the row gives it instead of growing to the screenshot's height. */
  contain: size;
  flex: 1;
  min-height: 300px;
  margin: 24px;
  overflow: hidden;
  border-radius: 12px;
  box-shadow: var(--home-ring);
  -webkit-mask-image: linear-gradient(to bottom, #000 70%, transparent);
  mask-image: linear-gradient(to bottom, #000 70%, transparent);
}

.tile-media :deep(.screenshot) {
  width: 960px;
  max-width: none;
  border-radius: 0;
  box-shadow: none;
}

/* A sign-in page in miniature: the ways in and the languages. */
.mini-signin {
  display: flex;
  flex: 1;
  flex-direction: column;
  justify-content: center;
  gap: 10px;
  margin: 24px;
  padding: 24px;
  border-radius: 12px;
  background-color: var(--vp-c-bg);
  box-shadow: var(--home-ring);
}

.mini-button {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  padding: 8px 12px;
  border-radius: 8px;
  box-shadow: var(--home-ring);
  color: var(--vp-c-text-1);
  font-size: 14px;
  font-weight: 600;
  line-height: 20px;
}

.mini-button.primary {
  background-color: var(--vp-button-brand-bg);
  box-shadow: none;
  color: var(--vp-button-brand-text);
}

.mini-button svg {
  width: 16px;
  height: 16px;
  fill: none;
  stroke: currentColor;
  stroke-linecap: round;
  stroke-linejoin: round;
  stroke-width: 2;
}

.mini-divider {
  color: var(--vp-c-text-3);
  font-size: 13px;
  text-align: center;
}

.languages {
  display: flex;
  justify-content: center;
  gap: 4px;
  margin-top: 6px;
}

.language {
  padding: 2px 10px;
  border-radius: 999px;
  color: var(--vp-c-text-3);
  font-size: 13px;
  line-height: 20px;
}

.language.active {
  background-color: var(--vp-c-brand-soft);
  color: var(--vp-c-brand-1);
  font-weight: 600;
}

/* Code */
.code {
  margin: 20px 24px 24px;
  padding: 14px 16px;
  overflow-x: auto;
  border-radius: 10px;
  background-color: var(--vp-c-bg);
  box-shadow: var(--home-ring);
  color: var(--vp-c-text-1);
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
  line-height: 1.7;
}

.c-dim {
  color: var(--vp-c-text-2);
}

.c-fn {
  color: var(--vp-c-brand-1);
}

.c-str {
  color: var(--authora-ok);
}

.c-kw {
  color: var(--vp-c-brand-1);
}

/* Audit chain: three links joined by a line, each with its sequence number, event and hash. */
.chain {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin: 20px 24px 0;
  padding: 0;
  list-style: none;
}

.chain::before {
  content: '';
  position: absolute;
  top: 18px;
  bottom: 18px;
  left: 19px;
  width: 2px;
  background-color: var(--vp-c-brand-soft);
}

.link {
  position: relative;
  display: grid;
  grid-template-columns: auto minmax(0, 1fr) auto;
  align-items: center;
  gap: 12px;
  padding: 8px 12px 8px 8px;
  border-radius: 10px;
  background-color: var(--vp-c-bg);
  box-shadow: var(--home-ring);
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
  line-height: 20px;
}

.seq {
  padding: 0 4px;
  border-radius: 6px;
  background-color: var(--vp-c-brand-soft);
  color: var(--vp-c-brand-1);
}

.type {
  overflow: hidden;
  color: var(--vp-c-text-1);
  text-overflow: ellipsis;
  white-space: nowrap;
}

.hash {
  color: var(--vp-c-text-3);
}

.verified {
  align-self: flex-start;
  margin: 16px 24px 24px;
  padding: 4px 12px;
  border-radius: 999px;
  background-color: var(--authora-ok-soft);
  color: var(--authora-ok);
  font-size: 13px;
  font-weight: 600;
  line-height: 20px;
}

/* Second factors */
.otp {
  display: flex;
  gap: 6px;
  margin: 24px 24px 0;
}

.digit {
  display: grid;
  place-items: center;
  width: 40px;
  height: 48px;
  border-radius: 10px;
  background-color: var(--vp-c-bg);
  box-shadow: var(--home-ring);
  color: var(--vp-c-text-1);
  font-family: var(--vp-font-family-mono);
  font-size: 20px;
  font-weight: 600;
}

.digit:nth-child(3) {
  margin-right: 10px;
}

.factors {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin: 16px 24px 24px;
}

.factor {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 6px 12px;
  border-radius: 999px;
  background-color: var(--vp-c-brand-soft);
  color: var(--vp-c-brand-1);
  font-size: 13px;
  font-weight: 600;
  line-height: 20px;
}

.factor svg {
  width: 16px;
  height: 16px;
  fill: none;
  stroke: currentColor;
  stroke-linecap: round;
  stroke-linejoin: round;
  stroke-width: 2;
}

/* Refresh Token rotation and a replay */
.rotation,
.replay {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin: 24px 24px 0;
}

.replay {
  margin: 12px 24px 24px;
}

.token,
.revoked {
  padding: 6px 12px;
  border-radius: 8px;
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
  line-height: 20px;
  white-space: nowrap;
}

.token.used {
  background-color: var(--vp-c-bg);
  box-shadow: var(--home-ring);
  color: var(--vp-c-text-3);
  text-decoration: line-through;
}

.token.active {
  background-color: var(--authora-ok-soft);
  color: var(--authora-ok);
}

.token.bad,
.revoked {
  background-color: var(--authora-bad-soft);
  color: var(--authora-bad);
}

.revoked {
  font-weight: 700;
}

.arrow {
  color: var(--vp-c-text-3);
}

/* Three columns: Users wide next to sign-in, then three cells, then Refresh Tokens across the bottom. */
@media (min-width: 960px) {
  .bento {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .users {
    grid-column: span 2;
  }

  .tokens {
    grid-column: span 3;
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    align-items: center;
  }

  .tokens .tile-text {
    grid-row: 1 / 3;
    padding-bottom: 24px;
  }

  .tokens .rotation {
    grid-column: 2;
    align-self: end;
    margin-top: 24px;
  }

  .tokens .replay {
    grid-column: 2;
    align-self: start;
  }
}
</style>
