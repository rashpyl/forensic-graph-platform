# The web front end: the Vue app built once and served by nginx, which also terminates
# TLS and forwards /api to the API container. Build context: the frontend/ folder.

FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

FROM nginx:1.27-alpine
# openssl creates a self-signed certificate on the first start (see 10-self-signed-cert.sh).
RUN apk add --no-cache openssl
COPY nginx/default.conf /etc/nginx/conf.d/default.conf
COPY nginx/security-headers.inc /etc/nginx/conf.d/security-headers.inc
COPY nginx/10-self-signed-cert.sh /docker-entrypoint.d/10-self-signed-cert.sh
RUN chmod +x /docker-entrypoint.d/10-self-signed-cert.sh
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8443
