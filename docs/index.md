---
layout: home
markdownStyles: false
title: Authora
titleTemplate: Self-hosted OAuth 2.1 and OpenID Connect
footer: false
---

<!-- The homepage's sections are Vue components in .vitepress/theme/home/, with screenshots from docs/public/screenshots/. The commands of "Run it yourself" stay in Markdown for their highlighted, copyable code. HomeFooter replaces VitePress's footer here. -->

<HomeHero />

<HomeValues />

<HomeFeatures />

<section class="home-section" aria-labelledby="run-heading">
<div class="home-container run-grid">
<div class="run-text">
<p class="home-eyebrow">Run it yourself</p>
<h2 id="run-heading" class="home-title">Up and running in minutes.</h2>
<p class="home-lead">Two container images and a PostgreSQL database. Start it on your laptop with Docker Compose, then move the same images to production. <a class="home-more" href="/how-to/deploy-to-production">Deploy to production</a></p>
<ul class="run-promises" role="list">
<li><span class="home-icon" aria-hidden="true"><svg viewBox="0 0 24 24"><path d="M12 3l7 3v5c0 4.5-3 8.5-7 10-4-1.5-7-5.5-7-10V6l7-3z" /><path d="M9 12l2 2 4-4" /></svg></span><div><strong>Safe by default</strong>Refuses to start with an insecure production configuration.</div></li>
<li><span class="home-icon" aria-hidden="true"><svg viewBox="0 0 24 24"><circle cx="8" cy="15" r="4" /><path d="M11 12l8-8M16 7l3 3M14 9l2 2" /></svg></span><div><strong>Keys without downtime</strong>Authora rotates its signing keys itself, and publishes each one before it signs.</div></li>
<li><span class="home-icon" aria-hidden="true"><svg viewBox="0 0 24 24"><path d="M8 6h12M8 12h12M8 18h12" /><path d="M4 6h.01M4 12h.01M4 18h.01" /></svg></span><div><strong>An audit log you can prove</strong>Events are sealed into a hash chain you can verify and stream.</div></li>
<li><span class="home-icon" aria-hidden="true"><svg viewBox="0 0 24 24"><path d="M3 12h4l3-7 4 14 3-7h4" /></svg></span><div><strong>Observable</strong>Health checks, metrics, traces and documented log events.</div></li>
</ul>
</div>
<ol class="run-steps" aria-label="Quickstart with Docker Compose">
<li>
<p class="run-step-title">Get the code</p>
<div class="vp-doc">

```sh
git clone https://github.com/DuttonAlan/Authora.git && cd Authora
```

</div>
</li>
<li>
<p class="run-step-title">Create two certificates</p>
<div class="vp-doc">

```sh
mkdir -p secrets
openssl req -x509 -newkey rsa:2048 -nodes -days 365 -subj "/CN=localhost" \
  -addext "subjectAltName=DNS:localhost,IP:127.0.0.1" -keyout secrets/tls.key -out secrets/tls.crt
openssl req -x509 -newkey rsa:2048 -nodes -days 365 -subj "/CN=mailpit" \
  -addext "subjectAltName=DNS:mailpit" -keyout secrets/mail-tls.key -out secrets/mail-tls.crt
chmod 644 secrets/*
```

On Windows, run the commands in Git Bash and enter `export MSYS_NO_PATHCONV=1` first. Otherwise Git Bash turns `/CN=localhost` into a file path, and `openssl` fails.

</div>
</li>
<li>
<p class="run-step-title">Set the passwords</p>
<div class="vp-doc">

```sh
cp .env.example .env    # then set POSTGRES_PASSWORD and AUTHORA_ADMIN_PASSWORD
```

</div>
</li>
<li>
<p class="run-step-title">Start Authora</p>
<div class="vp-doc">

```sh
docker compose up --build
```

</div>
</li>
<li>
<p class="run-step-title">Sign in</p>
<div class="run-step-text">

Open <https://localhost:8443/admin/>, accept the self-signed certificate, and sign in with the administrator from `.env`. The [Getting started tutorial](tutorials/getting-started.md) walks through each step.

</div>
</li>
</ol>
</div>
</section>

<HomeStandards />

<HomeFaq />

<HomeCta />

<HomeFooter />
