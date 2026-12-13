# Stage 1: Build React + Tailwind CSS static bundle & pre-compress assets
FROM node:22-alpine AS build
WORKDIR /build

COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund

COPY index.html tsconfig.json vite.config.ts ./
COPY en ./en
COPY public ./public
COPY scripts ./scripts
COPY src ./src

RUN npm run typecheck \
    && npm test \
    && npm run build \
    && cd dist \
    && test -f index.html \
    && test -f en/index.html \
    && test -f site.webmanifest \
    && test -f en/site.webmanifest \
    && ls assets/*.*.css >/dev/null 2>&1 \
    && ls assets/*.*.js >/dev/null 2>&1 \
    && test ! -f assets/styles.css \
    && test -f assets/og-card.png \
    && test -f robots.txt \
    && test -f sitemap.xml \
    && find . -type f \( -name "*.html" -o -name "*.css" -o -name "*.js" -o -name "*.svg" -o -name "*.xml" -o -name "*.txt" -o -name "*.webmanifest" \) \
       -exec gzip -9 -k {} +

# Stage 2: Unprivileged Nginx runtime (non-root UID 101)
FROM nginxinc/nginx-unprivileged:1.27-alpine AS runtime
USER root
COPY security-headers.conf /etc/nginx/security-headers.conf
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY docker-entrypoint.sh /usr/local/bin/edufocus-landing-entrypoint.sh
RUN sed -i 's/\r$//' /usr/local/bin/edufocus-landing-entrypoint.sh /etc/nginx/security-headers.conf /etc/nginx/conf.d/default.conf \
    && chmod 0755 /usr/local/bin/edufocus-landing-entrypoint.sh \
    && chmod 0644 /etc/nginx/security-headers.conf /etc/nginx/conf.d/default.conf
COPY --from=build --chown=101:101 /build/dist/ /usr/share/nginx/html/

USER 101
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=5s --retries=3 \
    CMD ["wget", "-qO-", "http://127.0.0.1:8080/healthz"]

ENTRYPOINT ["/usr/local/bin/edufocus-landing-entrypoint.sh"]
