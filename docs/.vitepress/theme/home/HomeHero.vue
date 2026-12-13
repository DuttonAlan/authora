<script setup lang="ts">
// The homepage's opening, left-aligned: the headline, one sentence, the way in, and the product itself:
// the admin interface, with the sign-in page in front of its lower right corner.
import { withBase } from 'vitepress'
import Screenshot from './Screenshot.vue'
</script>

<template>
  <section class="home-hero">
    <div class="home-container">
      <div class="intro">
        <h1 class="home-title headline">Sign-in for your apps, on your own server.</h1>
        <p class="lead">The free, self-hosted OAuth 2.1 and OpenID Connect server for your applications.</p>
      </div>

      <div class="actions">
        <a class="home-button home-button-large" :href="withBase('/tutorials/getting-started')">Get started with Authora</a>
        <a class="home-more secondary" href="https://github.com/DuttonAlan/Authora">View on GitHub</a>
      </div>

      <div class="product">
        <div class="product-main">
          <Screenshot
            name="admin-overview"
            alt="The overview of Authora's admin interface: sign-ins, failed sign-ins, Client tokens issued and Users over the last 14 days, a chart of sign-ins per day and activity by area."
            eager
          />
        </div>
        <div class="product-front">
          <Screenshot
            name="sign-in"
            alt="Authora's sign-in page with fields for email and password."
            :width="480"
            :height="480"
            eager
          />
        </div>
      </div>
    </div>
  </section>
</template>

<style scoped>
.home-hero {
  padding: 48px 0 0;
}

.intro {
  max-width: 42rem;
}

.headline {
  font-size: clamp(2.75rem, 1.9rem + 3.2vw, 3.75rem);
}

.lead {
  max-width: 36rem;
  margin: 24px 0 0;
  color: var(--vp-c-text-2);
  font-size: clamp(1.75rem, 1.4rem + 1vw, 2.25rem);
  line-height: 1.25;
  text-wrap: pretty;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 16px 24px;
  margin-top: 40px;
}

.secondary {
  font-size: 20px;
  line-height: 28px;
}

.product {
  position: relative;
  margin-top: 56px;
  padding-bottom: 48px;
}

.product-main {
  width: 100%;
}

.product-front {
  display: none;
}

@media (min-width: 768px) {
  .home-hero {
    padding-top: 96px;
  }

  .product {
    margin-top: 72px;
  }

  .product-main {
    width: 86%;
  }

  .product-front {
    display: block;
    position: absolute;
    right: 0;
    bottom: 0;
    width: 22%;
    max-width: 240px;
  }

  .product-front :deep(.screenshot) {
    border-radius: 20px;
    box-shadow: inset 0 0 0 1px rgba(255, 255, 255, 0.1), 0 25px 50px -12px rgba(0, 0, 0, 0.75);
  }
}
</style>
