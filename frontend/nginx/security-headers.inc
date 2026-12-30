# Security headers of the web app (included in each location: add_header in a location
# replaces the inherited ones). Map tiles come from openstreetmap.org; styles need
# 'unsafe-inline' because Vue and Leaflet set element styles; no inline scripts.
# No HSTS: browsers would then force HTTPS on every localhost port, including the Vite
# dev server. A deployment under a real host name should add it.
add_header Content-Security-Policy "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https://*.tile.openstreetmap.org; connect-src 'self'; font-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'" always;
add_header X-Content-Type-Options "nosniff" always;
add_header X-Frame-Options "DENY" always;
add_header Referrer-Policy "no-referrer" always;
add_header Cross-Origin-Opener-Policy "same-origin" always;
