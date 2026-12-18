<script setup lang="ts">
// Where a documentation page is: Documentation > section > page, read from the sidebar (sidebar.mts).
import { computed } from 'vue'
import { useData, withBase } from 'vitepress'
import type { DefaultTheme } from 'vitepress/theme'

const { page, theme } = useData<DefaultTheme.Config>()

const trail = computed(() => {
  const link = `/${page.value.relativePath.replace(/\.md$/, '')}`
  const sections = theme.value.sidebar as DefaultTheme.SidebarItem[]

  for (const section of sections) {
    const item = section.items?.find((item) => item.link === link)
    if (item) {
      return [section.text, item.text]
    }
  }

  return []
})
</script>

<template>
  <nav v-if="trail.length" class="breadcrumbs" aria-label="Breadcrumbs">
    <ol>
      <li><a :href="withBase('/overview')">Documentation</a></li>
      <li v-for="(text, index) in trail" :key="text" :aria-current="index === trail.length - 1 ? 'page' : undefined">
        <span class="vpi-chevron-right chevron" aria-hidden="true" />{{ text }}
      </li>
    </ol>
  </nav>
</template>

<style scoped>
.breadcrumbs {
  margin-bottom: 28px;
  padding-bottom: 24px;
  border-bottom: 1px solid var(--vp-c-divider);
  font-size: 15px;
  line-height: 24px;
}

ol {
  display: flex;
  flex-wrap: wrap;
  margin: 0;
  padding: 0;
  list-style: none;
}

li {
  display: flex;
  align-items: center;
  color: var(--vp-c-text-2);
}

li[aria-current] {
  color: var(--vp-c-text-1);
}

a {
  color: var(--vp-c-text-2);
  transition: color 0.2s;
}

a:hover {
  color: var(--vp-c-text-1);
  text-decoration: underline;
  text-underline-offset: 3px;
}

.chevron {
  flex-shrink: 0;
  margin: 0 8px;
  font-size: 14px;
  color: var(--vp-c-text-3);
}
</style>
