<script setup lang="ts">
// The closing call to action: one panel with a border in the logo's gradient and a soft glow, the two ways in,
// and three links along its bottom edge: the documentation, the code, and what changed.
import { withBase } from 'vitepress'

const repository = 'https://github.com/DuttonAlan/Authora'

const links = [
  { title: 'Documentation', text: 'Tutorials, guides and the full reference', href: withBase('/overview') },
  { title: 'GitHub', text: 'Read the code or report a bug', href: repository },
  { title: 'Changelog', text: 'Every release and how to upgrade', href: `${repository}/blob/main/CHANGELOG.md` },
]
</script>

<template>
  <section class="home-section cta-section" aria-labelledby="cta-heading">
    <div class="home-container">
      <div class="panel">
        <div class="panel-inner">
          <span class="glow" aria-hidden="true"></span>
          <div class="cta">
            <img :src="withBase('/logo.svg')" alt="" width="56" height="56" />
            <h2 id="cta-heading" class="home-title">Run your own sign-in today.</h2>
            <p class="home-lead">Free, open source, and on your own server in minutes.</p>
            <div class="actions">
              <a class="home-button home-button-large" :href="withBase('/tutorials/getting-started')">Get started</a>
              <a class="home-button home-button-large home-button-quiet" :href="withBase('/tutorials/first-application')">
                Connect your first app
              </a>
            </div>
          </div>

          <ul class="links" role="list">
            <li v-for="link in links" :key="link.title">
              <a :href="link.href">
                <span class="link-title">{{ link.title }} <span aria-hidden="true">→</span></span>
                <span class="link-text">{{ link.text }}</span>
              </a>
            </li>
          </ul>
        </div>
      </div>
    </div>
  </section>
</template>

<style scoped>
.cta-section {
  padding-bottom: var(--home-section);
}

/* A 1px border in the logo's gradient: the gradient behind, the panel inset by 1px. */
.panel {
  padding: 1px;
  border-radius: 24px;
  background: var(--home-gradient);
}

.panel-inner {
  position: relative;
  overflow: hidden;
  border-radius: 23px;
  background-color: var(--vp-c-bg);
}

.glow {
  position: absolute;
  top: -40%;
  left: 50%;
  width: 80%;
  height: 90%;
  border-radius: 50%;
  background: radial-gradient(closest-side, var(--home-glow), transparent);
  transform: translateX(-50%);
}

.cta {
  position: relative;
  display: flex;
  flex-direction: column;
  align-items: center;
  padding: 72px 24px 56px;
  text-align: center;
}

.cta img {
  width: 56px;
  height: 56px;
  margin-bottom: 28px;
}

.home-lead {
  margin-inline: auto;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: 12px;
  margin-top: 36px;
}

.links {
  position: relative;
  display: grid;
  margin: 0;
  padding: 0;
  border-top: 1px solid var(--home-divider);
  list-style: none;
}

.links li + li {
  border-top: 1px solid var(--home-divider);
}

.links a {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: 20px 28px;
  transition: background-color 0.2s;
}

.links a:hover {
  background-color: var(--home-card);
}

.links a:focus-visible {
  outline: 2px solid var(--vp-c-brand-1);
  outline-offset: -2px;
}

.link-title {
  color: var(--vp-c-text-1);
  font-size: 16px;
  font-weight: 600;
  line-height: 24px;
}

.link-title span {
  color: var(--vp-c-brand-1);
}

.link-text {
  color: var(--vp-c-text-2);
  font-size: 14px;
  line-height: 22px;
}

@media (min-width: 768px) {
  .links {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }

  .links li + li {
    border-top: 0;
    border-left: 1px solid var(--home-divider);
  }
}
</style>
