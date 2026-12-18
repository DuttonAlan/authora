<script setup lang="ts">
// VitePress's layout with breadcrumbs above each documentation page, and GitHub as a text link at the right end of the
// navigation bar, like the other links.
// custom.css hides the GitHub icon there on wide screens; the menu behind the hamburger keeps it.
import DefaultTheme from 'vitepress/theme'
import Breadcrumbs from './Breadcrumbs.vue'

const { Layout } = DefaultTheme
</script>

<template>
  <Layout>
    <template #nav-bar-content-after>
      <a class="nav-github" href="https://github.com/DuttonAlan/Authora">GitHub</a>
    </template>
    <template #doc-before>
      <Breadcrumbs />
    </template>
  </Layout>
</template>

<style scoped>
.nav-github {
  display: none;
}

@media (min-width: 768px) {
  .nav-github {
    display: inline-flex;
    align-items: center;
    margin-left: 8px;
    padding: 8px 12px;
    border-radius: 8px;
    color: var(--vp-c-text-2);
    font-size: 14px;
    font-weight: 500;
    line-height: 20px;
    transition: color 0.2s, background-color 0.2s;
  }

  .nav-github:hover {
    background-color: var(--nav-link-hover-bg);
    color: var(--vp-c-text-1);
  }

  .nav-github:focus-visible {
    outline: 2px solid var(--vp-c-brand-1);
    outline-offset: 2px;
  }
}
</style>
