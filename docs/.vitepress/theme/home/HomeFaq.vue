<script setup lang="ts">
// Short answers to the questions people ask before trying Authora, all open, as cards in two columns.
// The one about production is set apart, because it is the one to read before trusting Authora with real data.
// Keep the answers in sync with the pages they link to.
import { withBase } from 'vitepress'

const questions = [
  {
    q: 'What is Authora?',
    a: 'An OAuth 2.1 authorization server and OpenID Connect provider that you run yourself. Your applications send people to Authora to sign in and get back standard tokens.',
    link: { text: 'Architecture', href: '/explanation/architecture' },
  },
  {
    q: 'Who is it for?',
    a: 'Small projects that want one place for sign-in across their applications, without a hosted service and without building authentication into every app.',
  },
  {
    q: 'What do I need to run it?',
    a: 'One container and one PostgreSQL database. Migrations ship as their own image, and an RSA key signs the ID Tokens.',
    link: { text: 'Deploy to production', href: '/how-to/deploy-to-production' },
  },
  {
    q: 'Does it work with my framework?',
    a: 'Authora speaks standard OAuth 2.1 and OpenID Connect, so any client library that supports the Authorization Code flow with PKCE can connect to it.',
    link: { text: 'Connect an application', href: '/how-to/connect-an-application' },
  },
  {
    q: 'Is it free?',
    a: 'Yes. Authora is open source under the MIT License.',
  },
  {
    q: 'Is it ready for production?',
    important: true,
    a: 'Authora is an early project and has not had an independent security audit. It passes the OpenID Foundation conformance tests it runs, but that is not a certification. Weigh that before you protect production data with it.',
    link: { text: 'Security model', href: '/explanation/security-model' },
  },
  {
    q: 'What is not supported?',
    a: 'Among others: self-registration with a password, passwordless sign-in with a passkey, front-channel logout and dynamic Client registration.',
    link: { text: 'Standards and limitations', href: '/reference/standards#not-supported' },
  },
]
</script>

<template>
  <section class="home-section" aria-labelledby="faq-heading">
    <div class="home-container">
      <p class="home-eyebrow">Questions</p>
      <h2 id="faq-heading" class="home-title">Before you try it.</h2>

      <div class="faq">
        <article v-for="item in questions" :key="item.q" class="home-card question" :class="{ important: item.important }">
          <h3>{{ item.q }}</h3>
          <p>
            {{ item.a }}
            <a v-if="item.link" class="home-more" :href="withBase(item.link.href)">{{ item.link.text }}</a>
          </p>
        </article>
      </div>
    </div>
  </section>
</template>

<style scoped>
.faq {
  margin-top: 56px;
  columns: 1;
  column-gap: 16px;
}

.question {
  margin-bottom: 16px;
  padding: 24px;
  break-inside: avoid;
}

.question.important {
  box-shadow: inset 0 0 0 1px var(--vp-c-brand-1);
}

h3 {
  margin: 0 0 8px;
  color: var(--vp-c-text-1);
  font-size: 18px;
  font-weight: 600;
  line-height: 1.35;
}

.question p {
  margin: 0;
  color: var(--vp-c-text-2);
  font-size: 16px;
  line-height: 1.55;
  text-wrap: pretty;
}

.home-more {
  display: inline-block;
  margin-left: 4px;
}

@media (min-width: 768px) {
  .faq {
    columns: 2;
  }
}
</style>
