#!/bin/sh
set -eu

SITE_SRC="/usr/share/nginx/html"
SITE_DST="/tmp/site"

rm -rf "$SITE_DST"
mkdir -p "$SITE_DST"
cp -R "$SITE_SRC"/. "$SITE_DST"/

RAW_URL="${EDUFOCUS_CLOUD_PUBLIC_URL:-}"
PUBLIC_URL="${RAW_URL%/}"

if [ -n "$PUBLIC_URL" ]; then
    if printf '%s' "$PUBLIC_URL" | grep -Eq '^https?://[A-Za-z0-9._:-]+(/[A-Za-z0-9._~/-]*)?$'; then
        if [ -f "$SITE_DST/sitemap.xml" ]; then
            sed -i "s|https://edufocus.local|${PUBLIC_URL}|g" "$SITE_DST/sitemap.xml"
        fi
        if [ -f "$SITE_DST/robots.txt" ]; then
            sed -i "s|^Sitemap: /sitemap.xml$|Sitemap: ${PUBLIC_URL}/sitemap.xml|g" "$SITE_DST/robots.txt"
        fi
        for html in "$SITE_DST/index.html" "$SITE_DST/en/index.html"; do
            if [ -f "$html" ]; then
                sed -i \
                    -e "s|rel=\"canonical\" href=\"/\"|rel=\"canonical\" href=\"${PUBLIC_URL}/\"|g" \
                    -e "s|rel=\"canonical\" href=\"/en/\"|rel=\"canonical\" href=\"${PUBLIC_URL}/en/\"|g" \
                    -e "s|hreflang=\"vi\" href=\"/\"|hreflang=\"vi\" href=\"${PUBLIC_URL}/\"|g" \
                    -e "s|hreflang=\"en\" href=\"/en/\"|hreflang=\"en\" href=\"${PUBLIC_URL}/en/\"|g" \
                    -e "s|hreflang=\"x-default\" href=\"/\"|hreflang=\"x-default\" href=\"${PUBLIC_URL}/\"|g" \
                    -e "s|property=\"og:url\" content=\"/\"|property=\"og:url\" content=\"${PUBLIC_URL}/\"|g" \
                    -e "s|property=\"og:url\" content=\"/en/\"|property=\"og:url\" content=\"${PUBLIC_URL}/en/\"|g" \
                    -e "s|property=\"og:image\" content=\"/assets/og-card.png\"|property=\"og:image\" content=\"${PUBLIC_URL}/assets/og-card.png\"|g" \
                    -e "s|name=\"twitter:image\" content=\"/assets/og-card.png\"|name=\"twitter:image\" content=\"${PUBLIC_URL}/assets/og-card.png\"|g" \
                    "$html"
            fi
        done

        for f in "$SITE_DST/index.html" "$SITE_DST/en/index.html" "$SITE_DST/sitemap.xml" "$SITE_DST/robots.txt"; do
            if [ -f "$f" ]; then
                gzip -9 -f -c "$f" > "${f}.gz"
            fi
        done
    else
        echo "Warning: Ignoring invalid EDUFOCUS_CLOUD_PUBLIC_URL format; keeping relative/default metadata URLs." >&2
    fi
fi

exec nginx -g "daemon off;"
