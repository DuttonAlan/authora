import DefaultTheme from 'vitepress/theme'
import type { Theme } from 'vitepress'
import Layout from './Layout.vue'
import Mermaid from './Mermaid.vue'
import HomeCta from './home/HomeCta.vue'
import HomeFaq from './home/HomeFaq.vue'
import HomeFeatures from './home/HomeFeatures.vue'
import HomeFooter from './home/HomeFooter.vue'
import HomeHero from './home/HomeHero.vue'
import HomeValues from './home/HomeValues.vue'
import HomeStandards from './home/HomeStandards.vue'
import './custom.css'
import './docs.css'
import './home/home.css'

export default {
  extends: DefaultTheme,
  Layout,
  enhanceApp({ app }) {
    app.component('Mermaid', Mermaid)
    app.component('HomeHero', HomeHero)
    app.component('HomeValues', HomeValues)
    app.component('HomeFeatures', HomeFeatures)
    app.component('HomeStandards', HomeStandards)
    app.component('HomeFaq', HomeFaq)
    app.component('HomeCta', HomeCta)
    app.component('HomeFooter', HomeFooter)
  },
} satisfies Theme
