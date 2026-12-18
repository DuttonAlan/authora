import type { DefaultTheme } from 'vitepress'

// The documentation pages. In a file of its own, because the website takes it from the latest release, together with
// the pages it links to; the rest of .vitepress/ comes from main (.github/workflows/docs.yml).
// Closed sections; VitePress opens the one of the current page. Breadcrumbs.vue reads the sections too.
export const sidebar: DefaultTheme.SidebarItem[] = [
  { text: 'Overview', link: '/overview' },
  {
    text: 'Tutorials',
    collapsed: true,
    items: [
      { text: 'Getting started', link: '/tutorials/getting-started' },
      { text: 'Your first application', link: '/tutorials/first-application' },
    ],
  },
  {
    text: 'How-to: running Authora',
    collapsed: true,
    items: [
      { text: 'Deploy to production', link: '/how-to/deploy-to-production' },
      { text: 'Configure a reverse proxy', link: '/how-to/configure-a-reverse-proxy' },
      { text: 'Monitor Authora', link: '/how-to/monitor-authora' },
      { text: 'Apply database migrations and upgrade', link: '/how-to/upgrade-authora' },
      { text: 'Persist Data Protection keys', link: '/how-to/persist-data-protection-keys' },
      { text: 'Rotate signing keys', link: '/how-to/rotate-signing-keys' },
      { text: 'Back up and restore', link: '/how-to/back-up-and-restore' },
      { text: 'Run Authora from source', link: '/how-to/run-from-source' },
    ],
  },
  {
    text: 'How-to: using Authora',
    collapsed: true,
    items: [
      { text: 'Connect an application', link: '/how-to/connect-an-application' },
      { text: 'Protect an API with introspection', link: '/how-to/protect-an-api' },
      { text: 'Manage users and access', link: '/how-to/manage-users-and-access' },
      { text: 'Choose how Users sign in', link: '/how-to/configure-sign-in' },
      { text: 'Allow self-registration', link: '/how-to/allow-self-registration' },
      { text: 'Require multi-factor authentication', link: '/how-to/require-multi-factor-authentication' },
      { text: 'Sign in with Google', link: '/how-to/sign-in-with-google' },
      { text: 'Add an external identity provider', link: '/how-to/add-an-external-identity-provider' },
      { text: 'Call the admin API', link: '/how-to/call-the-admin-api' },
      { text: 'Customize the sign-in pages', link: '/how-to/customize-the-sign-in-pages' },
    ],
  },
  {
    text: 'How-to: advanced',
    collapsed: true,
    items: [
      { text: 'Validate JWT Access Tokens', link: '/how-to/validate-jwt-access-tokens' },
      { text: 'Run several instances', link: '/how-to/run-several-instances' },
      { text: 'Check the integrity of the audit log', link: '/how-to/verify-the-audit-log' },
      { text: 'Run the conformance tests', link: '/how-to/run-the-conformance-tests' },
    ],
  },
  {
    text: 'Reference',
    collapsed: true,
    items: [
      { text: 'Configuration', link: '/reference/configuration' },
      { text: 'OAuth endpoints', link: '/reference/oauth-endpoints' },
      { text: 'OpenID Connect', link: '/reference/openid-connect' },
      { text: 'Admin API', link: '/reference/admin-api' },
      { text: 'Audit events', link: '/reference/audit-events' },
      { text: 'HTTP security headers and cookies', link: '/reference/http-security' },
      { text: 'Health checks', link: '/reference/health-checks' },
      { text: 'Log events', link: '/reference/log-events' },
      { text: 'Metrics and traces', link: '/reference/telemetry' },
      { text: 'Standards and limitations', link: '/reference/standards' },
    ],
  },
  {
    text: 'Explanation',
    collapsed: true,
    items: [
      { text: 'Architecture', link: '/explanation/architecture' },
      { text: 'The access model', link: '/explanation/access-model' },
      { text: 'Tokens, Grants and Sessions', link: '/explanation/tokens-and-sessions' },
      { text: 'Security model', link: '/explanation/security-model' },
      { text: 'The admin interface', link: '/explanation/admin-interface' },
      { text: 'Audit log integrity', link: '/explanation/audit-log-integrity' },
    ],
  },
]
