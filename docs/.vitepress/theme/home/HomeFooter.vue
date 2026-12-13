<script setup lang="ts">
// The homepage's footer: the wordmark and the project links on the left, groups of links in three columns on
// the right. The documentation pages keep VitePress's footer.
import { withBase } from 'vitepress'

const repository = 'https://github.com/DuttonAlan/Authora'

const project = [
  { text: 'GitHub', href: repository },
  { text: 'Releases', href: `${repository}/releases` },
  { text: 'Issues', href: `${repository}/issues` },
  { text: 'Changelog', href: `${repository}/blob/main/CHANGELOG.md` },
]

const columns = [
  [
    {
      title: 'Get started',
      links: [
        { text: 'Getting started', href: '/tutorials/getting-started' },
        { text: 'Your first application', href: '/tutorials/first-application' },
        { text: 'Deploy to production', href: '/how-to/deploy-to-production' },
        { text: 'Run from source', href: '/how-to/run-from-source' },
      ],
    },
    {
      title: 'Authora',
      links: [
        { text: 'Overview', href: '/overview' },
        { text: 'Architecture', href: '/explanation/architecture' },
        { text: 'Security model', href: '/explanation/security-model' },
        { text: 'Standards and limitations', href: '/reference/standards' },
      ],
    },
  ],
  [
    {
      title: 'Learn',
      links: [
        { text: 'Connect an application', href: '/how-to/connect-an-application' },
        { text: 'Protect an API', href: '/how-to/protect-an-api' },
        { text: 'Manage users and access', href: '/how-to/manage-users-and-access' },
        { text: 'Call the admin API', href: '/how-to/call-the-admin-api' },
      ],
    },
    {
      title: 'Reference',
      links: [
        { text: 'Configuration', href: '/reference/configuration' },
        { text: 'OAuth endpoints', href: '/reference/oauth-endpoints' },
        { text: 'OpenID Connect', href: '/reference/openid-connect' },
        { text: 'Admin API', href: '/reference/admin-api' },
      ],
    },
  ],
  [
    {
      title: 'Operate',
      links: [
        { text: 'Monitor Authora', href: '/how-to/monitor-authora' },
        { text: 'Upgrade Authora', href: '/how-to/upgrade-authora' },
        { text: 'Back up and restore', href: '/how-to/back-up-and-restore' },
        { text: 'Rotate signing keys', href: '/how-to/rotate-signing-keys' },
        { text: 'Security policy', href: `${repository}/blob/main/SECURITY.md` },
      ],
    },
  ],
]

const href = (link: string) => (link.startsWith('http') ? link : withBase(link))
</script>

<template>
  <footer class="home-footer">
    <div class="home-container footer-grid">
      <div class="brand">
        <a class="brand-link" :href="withBase('/')">
          <img :src="withBase('/logo.svg')" alt="" width="24" height="24" />
          <span>Authora</span>
        </a>
        <p class="label">Open source</p>
        <ul class="project" role="list">
          <li v-for="link in project" :key="link.text">
            <a :href="link.href">{{ link.text }}</a>
          </li>
        </ul>
        <p class="legal">MIT License · © Alan Dutton</p>
      </div>

      <div class="columns">
        <div v-for="(column, index) in columns" :key="index" class="column">
          <nav v-for="group in column" :key="group.title" :aria-label="group.title">
            <h2>{{ group.title }}</h2>
            <ul role="list">
              <li v-for="link in group.links" :key="link.text">
                <a :href="href(link.href)">{{ link.text }}</a>
              </li>
            </ul>
          </nav>
        </div>
      </div>
    </div>
  </footer>
</template>

<style scoped>
.home-footer {
  padding: 48px 0 96px;
}

.footer-grid {
  display: grid;
  gap: 48px;
}

.brand-link {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  color: var(--vp-c-text-1);
  font-size: 22px;
  font-weight: 700;
  letter-spacing: -0.01em;
}

.label {
  margin: 20px 0 8px;
  color: var(--vp-c-text-2);
  font-size: 14px;
  line-height: 20px;
}

.project {
  display: grid;
  grid-template-columns: repeat(2, max-content);
  gap: 4px 24px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.project a {
  color: var(--vp-c-text-1);
  font-size: 14px;
  font-weight: 600;
  line-height: 20px;
}

.legal {
  margin: 24px 0 0;
  color: var(--vp-c-text-2);
  font-size: 14px;
  line-height: 20px;
}

.columns {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 32px 24px;
}

.column {
  display: flex;
  flex-direction: column;
  gap: 32px;
}

h2 {
  margin: 0 0 8px;
  color: var(--vp-c-text-2);
  font-size: 16px;
  font-weight: 400;
  line-height: 24px;
}

.column ul {
  display: flex;
  flex-direction: column;
  gap: 4px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.column a {
  color: var(--vp-c-text-1);
  font-size: 16px;
  font-weight: 600;
  line-height: 24px;
}

.footer-grid a:hover {
  color: var(--vp-c-brand-1);
}

.footer-grid a:focus-visible {
  outline: 2px solid var(--vp-c-brand-1);
  outline-offset: 2px;
}

@media (min-width: 768px) {
  .columns {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
}

@media (min-width: 960px) {
  .footer-grid {
    grid-template-columns: minmax(0, 1fr) minmax(0, 1.1fr);
  }
}
</style>
