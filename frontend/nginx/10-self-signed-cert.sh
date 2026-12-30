#!/bin/sh
# Runs before nginx starts (nginx image's /docker-entrypoint.d). Creates a self-signed
# certificate for localhost unless one is already in /etc/nginx/certs (a volume, so the
# certificate and the browser's exception for it survive restarts). To use a trusted
# certificate instead, put cert.pem and key.pem into that volume.
set -eu
dir=/etc/nginx/certs
if [ ! -s "$dir/cert.pem" ] || [ ! -s "$dir/key.pem" ]; then
  mkdir -p "$dir"
  openssl req -x509 -newkey rsa:2048 -nodes -days 825 \
    -subj "/CN=localhost" \
    -addext "subjectAltName=DNS:localhost,IP:127.0.0.1" \
    -keyout "$dir/key.pem" -out "$dir/cert.pem" 2>/dev/null
  chmod 600 "$dir/key.pem"
  echo "10-self-signed-cert.sh: created a self-signed certificate for localhost"
fi
