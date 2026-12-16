<script setup lang="ts">
// Why Authora, drawn as the setup it describes: your apps talk the standard protocols to Authora, which runs with its
// database inside your own server. The three statements below are numbered like the parts of the drawing.
import { withBase } from 'vitepress'

const apps = ['Web app', 'Browser app', 'API']

const values = [
  {
    title: 'Your apps speak the standard.',
    text: 'OAuth 2.1 and OpenID Connect, so the client libraries you already use connect without custom code.',
  },
  {
    title: 'Your setup stays small.',
    text: 'One container and one database. Nothing else to run, and nothing to subscribe to.',
  },
  {
    title: 'Your users are yours.',
    text: 'Accounts, sessions and the audit log live in your own PostgreSQL database. No hosted service sits in between.',
  },
]
</script>

<template>
  <section id="features" class="home-section" aria-labelledby="values-heading">
    <div class="home-container">
      <p class="home-eyebrow">Why Authora</p>
      <h2 id="values-heading" class="home-title">Yours, from end to end.</h2>

      <figure class="diagram home-card" aria-label="Your apps connect to Authora with OAuth 2.1 and OpenID Connect. Authora and its PostgreSQL database run on your own server.">
        <div class="apps" aria-hidden="true">
          <span class="marker">1</span>
          <span v-for="app in apps" :key="app" class="app">{{ app }}</span>
        </div>

        <div class="wire" aria-hidden="true">
          <span class="wire-label">OAuth 2.1 · OpenID Connect</span>
          <span class="wire-line"><span class="pulse"></span></span>
        </div>

        <div class="server" aria-hidden="true">
          <span class="server-label">Your server</span>

          <div class="node authora">
            <span class="marker">2</span>
            <img :src="withBase('/logo.svg')" alt="" width="40" height="40" />
            <span class="node-name">Authora</span>
            <span class="node-meta">One container · MIT License</span>
          </div>

          <div class="wire short">
            <span class="wire-line"><span class="pulse"></span></span>
          </div>

          <div class="node database">
            <span class="marker">3</span>
            <svg viewBox="0 0 24 24">
              <ellipse cx="12" cy="6" rx="7" ry="3" />
              <path d="M5 6v6c0 1.7 3.1 3 7 3s7-1.3 7-3V6" />
              <path d="M5 12v6c0 1.7 3.1 3 7 3s7-1.3 7-3v-6" />
            </svg>
            <span class="node-name">PostgreSQL</span>
            <span class="node-meta">Users · sessions · audit log</span>
          </div>
        </div>
      </figure>

      <ol class="values">
        <li v-for="(value, index) in values" :key="value.title" class="value">
          <span class="marker" aria-hidden="true">{{ index + 1 }}</span>
          <h3>{{ value.title }}</h3>
          <p>{{ value.text }}</p>
        </li>
      </ol>
    </div>
  </section>
</template>

<style scoped>
/* The drawing: apps, a wire, and the server with Authora and its database. Stacked on narrow screens. */
.diagram {
  display: flex;
  flex-direction: column;
  align-items: stretch;
  gap: 0;
  margin: 48px 0 0;
  padding: 32px 24px;
  background-image: radial-gradient(var(--vp-c-divider) 1px, transparent 1px);
  background-size: 20px 20px;
}

.marker {
  display: inline-grid;
  flex: none;
  place-items: center;
  width: 24px;
  height: 24px;
  border-radius: 50%;
  background-color: var(--vp-c-brand-1);
  color: var(--vp-c-bg);
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
  font-weight: 700;
}

.apps {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: center;
  gap: 8px;
}

.app {
  padding: 8px 14px;
  border-radius: 10px;
  background-color: var(--vp-c-bg);
  box-shadow: var(--home-ring);
  color: var(--vp-c-text-1);
  font-size: 14px;
  font-weight: 600;
  line-height: 20px;
}

/* A wire with a dot running along it: vertical when stacked, horizontal side by side. */
.wire {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
  padding: 12px 0;
}

.wire-label {
  color: var(--vp-c-text-2);
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
  white-space: nowrap;
}

.wire-line {
  position: relative;
  width: 2px;
  height: 40px;
  overflow: hidden;
  background-color: var(--vp-c-brand-soft);
}

.pulse {
  position: absolute;
  left: 0;
  width: 2px;
  height: 12px;
  background-color: var(--vp-c-brand-1);
  animation: run-down 2.4s ease-in-out infinite;
}

@keyframes run-down {
  from { top: -12px; }
  to { top: 100%; }
}

@keyframes run-right {
  from { left: -12px; }
  to { left: 100%; }
}

.server {
  position: relative;
  display: flex;
  flex-direction: column;
  align-items: stretch;
  padding: 32px 16px 16px;
  border: 1.5px dashed var(--vp-c-text-3);
  border-radius: 16px;
}

.server-label {
  position: absolute;
  top: -11px;
  left: 16px;
  padding: 0 8px;
  background-color: var(--home-card);
  color: var(--vp-c-text-2);
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
  line-height: 20px;
}

.node {
  position: relative;
  display: grid;
  grid-template-columns: 40px minmax(0, 1fr);
  align-items: center;
  column-gap: 14px;
  padding: 16px;
  border-radius: 14px;
  background-color: var(--vp-c-bg);
  box-shadow: var(--home-ring), var(--home-shadow);
}

.node > .marker {
  position: absolute;
  top: -10px;
  right: -10px;
}

.node img,
.node svg {
  grid-row: span 2;
  width: 40px;
  height: 40px;
}

.node svg {
  padding: 6px;
  border-radius: 10px;
  background-color: var(--vp-c-brand-soft);
  fill: none;
  stroke: var(--vp-c-brand-1);
  stroke-linecap: round;
  stroke-linejoin: round;
  stroke-width: 1.75;
}

.authora {
  box-shadow: inset 0 0 0 1px var(--vp-c-brand-1), 0 0 48px -8px var(--home-glow);
}

.node-name {
  color: var(--vp-c-text-1);
  font-size: 17px;
  font-weight: 600;
  line-height: 1.3;
}

.node-meta {
  color: var(--vp-c-text-2);
  font-size: 13px;
  line-height: 1.4;
}

.wire.short {
  padding: 0;
}

.wire.short .wire-line {
  height: 28px;
}

/* The three statements, numbered like the drawing. */
.values {
  display: grid;
  gap: 32px;
  margin: 48px 0 0;
  padding: 0;
  list-style: none;
}

.value {
  padding-top: 20px;
  border-top: 1px solid var(--vp-c-divider);
}

.value h3 {
  margin: 16px 0 8px;
  color: var(--vp-c-text-1);
  font-size: 20px;
  font-weight: 600;
  line-height: 1.3;
}

.value p {
  margin: 0;
  color: var(--vp-c-text-2);
  font-size: 16px;
  line-height: 1.55;
  text-wrap: pretty;
}

@media (min-width: 768px) {
  .values {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
}

@media (min-width: 960px) {
  .diagram {
    flex-direction: row;
    align-items: center;
    padding: 56px 48px;
  }

  .apps {
    flex-direction: column;
    align-items: stretch;
    position: relative;
  }

  .apps > .marker {
    position: absolute;
    top: -10px;
    right: -10px;
    z-index: 1;
  }

  .wire {
    flex: 1;
    min-width: 120px;
    padding: 0 12px;
  }

  .wire-line {
    width: 100%;
    height: 2px;
  }

  .pulse {
    top: 0;
    width: 12px;
    height: 2px;
    animation-name: run-right;
  }

  .server {
    flex-direction: row;
    align-items: center;
    padding: 32px 24px 24px;
  }

  .node {
    min-width: 220px;
  }

  .wire.short {
    flex: none;
    width: 56px;
    min-width: 0;
    padding: 0;
  }

  .wire.short .wire-line {
    height: 2px;
  }
}

@media (prefers-reduced-motion: reduce) {
  .pulse {
    display: none;
  }
}
</style>
