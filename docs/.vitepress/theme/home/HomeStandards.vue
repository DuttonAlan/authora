<script setup lang="ts">
// The conformance results as a small dashboard: the total, one bar per test plan, and the specifications
// Authora implements as chips, grouped. Keep the numbers in sync with docs/reference/standards.md.
import { withBase } from 'vitepress'

const plans = [
  { name: 'Basic OP', modules: 35 },
  { name: 'RP-Initiated Logout OP', modules: 11 },
  { name: 'Back-Channel Logout OP', modules: 2 },
]

const total = plans.reduce((sum, plan) => sum + plan.modules, 0)

const groups = [
  {
    title: 'OAuth',
    specs: [
      { id: 'OAuth 2.1', name: 'Authorization framework' },
      { id: 'RFC 7636', name: 'PKCE' },
      { id: 'RFC 7009', name: 'Token Revocation' },
      { id: 'RFC 7662', name: 'Token Introspection' },
      { id: 'RFC 9207', name: 'Issuer Identification' },
      { id: 'RFC 8414', name: 'Server Metadata' },
      { id: 'RFC 7517', name: 'JSON Web Key' },
      { id: 'RFC 9457', name: 'Problem Details' },
    ],
  },
  {
    title: 'OpenID Connect',
    specs: [
      { id: 'Core 1.0', name: 'ID Tokens and UserInfo' },
      { id: 'Discovery 1.0', name: 'openid-configuration' },
      { id: 'RP-Initiated Logout 1.0', name: 'Sign-out from apps' },
      { id: 'Back-Channel Logout 1.0', name: 'Sign-out notifications' },
    ],
  },
  {
    title: 'Sign-in',
    specs: [
      { id: 'RFC 6238', name: 'Authenticator apps (TOTP)' },
      { id: 'WebAuthn Level 2', name: 'Passkeys' },
      { id: 'RFC 8176', name: 'Authentication methods' },
    ],
  },
]
</script>

<template>
  <section class="home-section" aria-labelledby="standards-heading">
    <div class="home-container">
      <p class="home-eyebrow">Conformance</p>
      <h2 id="standards-heading" class="home-title">Tested against the specifications.</h2>
      <p class="home-lead">
        Every pull request runs the OpenID Foundation’s conformance suite against the container. A result that
        changes fails the build.
        <a class="home-more" :href="withBase('/reference/standards')">Standards and limitations</a>
      </p>

      <div class="board">
        <div class="home-card results">
          <p class="total"><span class="total-number">{{ total }}</span> test modules</p>
          <p class="passing"><span aria-hidden="true">✓</span> none failing</p>

          <ul class="plans" role="list">
            <li v-for="plan in plans" :key="plan.name" class="plan">
              <div class="plan-row">
                <span class="plan-name">{{ plan.name }}</span>
                <span class="plan-count">{{ plan.modules }} modules, none failing</span>
              </div>
              <span class="bar" aria-hidden="true"><span class="bar-fill"></span></span>
            </li>
          </ul>

          <p class="disclaimer">Passing these tests is not a certification. Authora is not certified by the OpenID Foundation.</p>
        </div>

        <div class="specs">
          <div v-for="group in groups" :key="group.title" class="group">
            <h3>{{ group.title }}</h3>
            <ul role="list">
              <li v-for="spec in group.specs" :key="spec.id" class="chip">
                <span class="chip-id">{{ spec.id }}</span>
                <span class="chip-name">{{ spec.name }}</span>
              </li>
            </ul>
          </div>
        </div>
      </div>
    </div>
  </section>
</template>

<style scoped>
.board {
  display: grid;
  gap: 40px;
  margin-top: 56px;
}

.board > * {
  min-width: 0;
}

.results {
  padding: 32px;
}

.total {
  margin: 0;
  color: var(--vp-c-text-1);
  font-size: 20px;
  font-weight: 500;
  line-height: 1.2;
}

.total-number {
  display: block;
  background: var(--home-gradient-text);
  -webkit-background-clip: text;
  background-clip: text;
  color: transparent;
  font-size: 88px;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
  letter-spacing: -0.04em;
  line-height: 1;
}

.passing {
  display: inline-block;
  margin: 16px 0 0;
  padding: 4px 12px;
  border-radius: 999px;
  background-color: var(--authora-ok-soft);
  color: var(--authora-ok);
  font-size: 13px;
  font-weight: 600;
  line-height: 20px;
}

.plans {
  display: flex;
  flex-direction: column;
  gap: 16px;
  margin: 32px 0 0;
  padding: 0;
  list-style: none;
}

.plan-row {
  display: flex;
  justify-content: space-between;
  gap: 16px;
  margin-bottom: 8px;
  font-size: 15px;
  line-height: 22px;
}

.plan-name {
  color: var(--vp-c-text-1);
  font-weight: 500;
}

.plan-count {
  color: var(--vp-c-text-2);
  font-variant-numeric: tabular-nums;
}

.bar {
  display: block;
  height: 6px;
  overflow: hidden;
  border-radius: 3px;
  background-color: var(--home-divider);
}

.bar-fill {
  display: block;
  width: 100%;
  height: 100%;
  background-color: var(--authora-ok);
}

.disclaimer {
  margin: 28px 0 0;
  color: var(--vp-c-text-2);
  font-size: 13px;
  line-height: 20px;
}

.specs {
  display: flex;
  flex-direction: column;
  gap: 28px;
}

h3 {
  margin: 0 0 12px;
  color: var(--vp-c-text-2);
  font-size: 14px;
  font-weight: 500;
  line-height: 20px;
}

.group ul {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.chip {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  padding: 6px 12px;
  border-radius: 999px;
  background-color: var(--home-card);
  box-shadow: var(--home-ring);
  font-size: 13px;
  line-height: 20px;
}

.chip-id {
  color: var(--vp-c-text-1);
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
}

.chip-name {
  color: var(--vp-c-text-2);
}

@media (min-width: 960px) {
  .board {
    grid-template-columns: minmax(0, 0.9fr) minmax(0, 1.1fr);
    gap: 64px;
    align-items: start;
  }
}
</style>
