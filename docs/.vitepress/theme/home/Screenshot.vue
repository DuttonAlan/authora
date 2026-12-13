<script setup lang="ts">
// A screenshot from docs/public/screenshots, in the light or dark version to match the site.
// Both images are in the page; home.css shows the one for the current theme (VitePress toggles the class .dark).
// inset: only the top-left corner is rounded, for a screenshot that runs off the right and bottom of its card.
// The screenshots were taken from a local Authora with demo data; retake both versions together.
import { withBase } from 'vitepress'

withDefaults(
  defineProps<{
    name: string
    alt: string
    width?: number
    height?: number
    eager?: boolean
    inset?: boolean
  }>(),
  { width: 1440, height: 900, eager: false, inset: false },
)
</script>

<template>
  <figure class="screenshot" :class="{ inset }">
    <img
      class="screenshot-light"
      :src="withBase(`/screenshots/${name}-light.png`)"
      :alt="alt"
      :width="width"
      :height="height"
      :loading="eager ? 'eager' : 'lazy'"
      decoding="async"
    />
    <img
      class="screenshot-dark"
      :src="withBase(`/screenshots/${name}-dark.png`)"
      :alt="alt"
      :width="width"
      :height="height"
      :loading="eager ? 'eager' : 'lazy'"
      decoding="async"
    />
  </figure>
</template>

<style scoped>
.screenshot {
  margin: 0;
  overflow: hidden;
  border-radius: 12px;
  background-color: var(--vp-c-bg);
  box-shadow: var(--home-ring), var(--home-shadow);
}

.screenshot.inset {
  border-radius: 12px 0 0 0;
}

img {
  display: block;
  width: 100%;
  height: auto;
}
</style>
