import { copyFileSync } from 'node:fs'
import { join, posix } from 'node:path'
import { defineConfig } from 'vitepress'
import { sidebar } from './sidebar.mts'

const repository = 'https://github.com/DuttonAlan/Authora'

export default defineConfig({
  title: 'Authora',
  description:
    'A lightweight, self-hosted identity and access management server: OAuth 2.1 authorization server and OpenID Connect provider, built on .NET and PostgreSQL.',
  lang: 'en-US',
  base: '/',
  cleanUrls: true,

  // A product site: dark by default. Visitors can switch.
  appearance: 'dark',

  // The guides link to a local Authora at https://localhost:….
  ignoreDeadLinks: 'localhostLinks',

  // docs/README.md is the index on GitHub; on the website it is the documentation overview, index.md is the homepage.
  rewrites: {
    'README.md': 'overview.md',
  },

  // The homepage, README and tutorial download the quick start from https://getauthora.dev/compose.yaml.
  buildEnd({ srcDir, outDir }) {
    copyFileSync(join(srcDir, '../examples/quick-start/compose.yaml'), join(outDir, 'compose.yaml'))
  },

  head: [
    ['link', { rel: 'icon', type: 'image/svg+xml', href: '/logo.svg' }],
    ['meta', { name: 'theme-color', media: '(prefers-color-scheme: light)', content: '#ffffff' }],
    ['meta', { name: 'theme-color', media: '(prefers-color-scheme: dark)', content: '#0f1217' }],
    ['meta', { property: 'og:type', content: 'website' }],
    ['meta', { property: 'og:site_name', content: 'Authora' }],
    ['meta', { property: 'og:title', content: 'Authora: self-hosted OAuth 2.1 and OpenID Connect' }],
    ['meta', { property: 'og:description', content: 'Sign-in for your apps, on your own server.' }],
    ['meta', { property: 'og:image', content: 'https://getauthora.dev/og-image.png' }],
    ['meta', { name: 'twitter:card', content: 'summary_large_image' }],
  ],

  markdown: {
    config(md) {
      // Links that leave docs/ (CHANGELOG.md, SECURITY.md, Dockerfile, …) point to the file on GitHub.
      const linkOpen = md.renderer.rules.link_open
      md.renderer.rules.link_open = (tokens, idx, options, env, self) => {
        const href = tokens[idx].attrGet('href')
        if (href?.startsWith('../')) {
          const target = posix.normalize(posix.join('docs', posix.dirname(env.relativePath), href))
          if (!target.startsWith('docs/')) {
            tokens[idx].attrSet('href', `${repository}/blob/main/${target}`)
          }
        }
        return linkOpen ? linkOpen(tokens, idx, options, env, self) : self.renderToken(tokens, idx, options)
      }

      // Mermaid diagrams are rendered in the browser by the Mermaid component (theme/Mermaid.vue).
      const fence = md.renderer.rules.fence!
      md.renderer.rules.fence = (tokens, idx, options, env, self) => {
        const token = tokens[idx]
        if (token.info.trim() === 'mermaid') {
          return `<Mermaid code="${encodeURIComponent(token.content)}" />`
        }
        return fence(tokens, idx, options, env, self)
      }
    },
  },

  themeConfig: {
    logo: '/logo.svg',

    // Shown left, right after the wordmark (custom.css). Layout.vue adds GitHub at the right end.
    // Documentation is not marked active on the two pages that have their own link.
    nav: [
      { text: 'Get started', link: '/tutorials/getting-started' },
      {
        text: 'Documentation',
        link: '/overview',
        activeMatch: '^/(?!tutorials/getting-started|reference/admin-api)(overview|tutorials|how-to|reference|explanation)',
      },
      { text: 'Admin API', link: '/reference/admin-api' },
      { text: 'Changelog', link: `${repository}/blob/main/CHANGELOG.md` },
    ],

    sidebar,

    socialLinks: [{ icon: 'github', link: repository }],

    search: { provider: 'local' },

    editLink: {
      pattern: `${repository}/edit/main/docs/:path`,
      text: 'Edit this page on GitHub',
    },

    outline: { level: [2, 3] },

    notFound: {
      title: 'Page not found',
      quote: 'This page may have moved. Try the search above, or start again from the homepage.',
      linkLabel: 'Go to the homepage',
      linkText: 'Go to the homepage',
    },

    footer: {
      message: 'Released under the MIT License.',
      copyright: 'Copyright © Alan Dutton',
    },
  },
})
