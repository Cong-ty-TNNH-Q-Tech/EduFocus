# Stage 1: Validate & pre-compress static assets
FROM alpine:3.21 AS build
WORKDIR /build
COPY site/ ./

RUN test -f index.html \
    && test -f en/index.html \
    && test -f assets/styles.css \
    && test -f assets/app.js \
    && test -f assets/og-card.png \
    && test -f robots.txt \
    && test -f sitemap.xml \
    && find . -type f \( -name "*.html" -o -name "*.css" -o -name "*.js" -o -name "*.svg" -o -name "*.xml" -o -name "*.webmanifest" \) \
       -exec gzip -9 -k {} +

# Stage 2: Unprivileged Nginx runtime (non-root UID 101)
FROM nginxinc/nginx-unprivileged:1.27-alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build --chown=101:101 /build/ /usr/share/nginx/html/

USER 101
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=5s --retries=3 \
    CMD ["wget", "-qO-", "http://127.0.0.1:8080/healthz"]
