#!/bin/sh
# Makes the TLS self-check fixtures used by Tests/SelfCheck/TlsStrictChecks.cs. Test fixtures only: throwaway keys and
# throwaway CAs for 127.0.0.1. They are not secrets and must not be used anywhere else. Nothing made here is committed
# (see .gitignore in this folder).
# Usage: sh make-tls-selfcheck-fixture.sh             writes the fixtures that are missing (no arguments: nothing else is written)
#        FORCE=1 sh make-tls-selfcheck-fixture.sh     regenerates every fixture with new keys
# Outputs, all in this folder and nowhere else:
#   tls-selfcheck.pfx                 RSA 2048 self-signed certificate for 127.0.0.1 (Tls.Strict.Socket.*)
#   tls-selfcheck-ecdsa.pfx           ECDSA prime256v1 leaf for 127.0.0.1, signed by the first throwaway CA (Tls.Strict.BtlsNative.*)
#   tls-selfcheck-ecdsa-ca.pem        the first throwaway CA certificate only (the matching CA bundle)
#   tls-selfcheck-ecdsa-wrong-ca.pem  a second throwaway CA certificate only (the wrong CA bundle)
# Needs openssl 1.1.1 or later. The PFX files use the 3DES/SHA1 PBE, which .NET Framework 4.8 and Mono can open.
# Private keys are written to a temporary folder inside this folder, and that folder is removed on exit.
set -eu

HERE="$(cd "$(dirname "$0")" && pwd)"
PASS="arisen-selfcheck"
RSA_NAME="tls-selfcheck.pfx"
EC_NAME="tls-selfcheck-ecdsa.pfx"
EC_CA_NAME="tls-selfcheck-ecdsa-ca.pem"
EC_WRONG_CA_NAME="tls-selfcheck-ecdsa-wrong-ca.pem"
FORCE="${FORCE:-0}"

# Inside this folder, never under /tmp. Each output is moved into place only when it is complete.
WORK="$(mktemp -d "$HERE/.tlsgen.XXXXXX")"
trap 'rm -f "$WORK"/*; rmdir "$WORK" 2>/dev/null || true' EXIT

have() {
  [ -s "$HERE/$1" ]
}

if [ "$FORCE" = "1" ] || ! have "$RSA_NAME"; then
  openssl req -x509 -newkey rsa:2048 -nodes -sha256 -days 3650 \
    -subj "/CN=127.0.0.1" -addext "subjectAltName=IP:127.0.0.1" \
    -keyout "$WORK/rsa-key.pem" -out "$WORK/rsa-cert.pem" >/dev/null 2>&1

  openssl pkcs12 -export -inkey "$WORK/rsa-key.pem" -in "$WORK/rsa-cert.pem" -name tls-selfcheck \
    -passout "pass:$PASS" -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1 \
    -out "$WORK/$RSA_NAME"

  test -s "$WORK/$RSA_NAME"
  mv -f "$WORK/$RSA_NAME" "$HERE/$RSA_NAME"
  echo "wrote $HERE/$RSA_NAME (RSA 2048; password is the check constant; do not reuse)"
else
  echo "kept $HERE/$RSA_NAME"
fi

# The three ECDSA files are one set: they are regenerated together, and the PFX is moved last.
if [ "$FORCE" = "1" ] || ! have "$EC_NAME" || ! have "$EC_CA_NAME" || ! have "$EC_WRONG_CA_NAME"; then
  # Throwaway CA, and a second throwaway CA for the wrong-bundle case.
  openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -sha256 -days 3650 \
    -subj "/CN=tls-selfcheck throwaway CA" \
    -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" \
    -keyout "$WORK/ca-key.pem" -out "$WORK/ca-cert.pem" >/dev/null 2>&1

  openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -sha256 -days 3650 \
    -subj "/CN=tls-selfcheck throwaway CA 2" \
    -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" \
    -keyout "$WORK/wrong-ca-key.pem" -out "$WORK/wrong-ca-cert.pem" >/dev/null 2>&1

  # ECDSA leaf for 127.0.0.1, signed by the first CA only. The PFX holds the leaf key and leaf certificate, not the CA.
  printf '%s\n' "subjectAltName=IP:127.0.0.1" "basicConstraints=critical,CA:FALSE" \
    "keyUsage=critical,digitalSignature" "extendedKeyUsage=serverAuth" > "$WORK/leaf-ext.cnf"

  openssl req -new -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes \
    -subj "/CN=127.0.0.1" -keyout "$WORK/leaf-key.pem" -out "$WORK/leaf.csr" >/dev/null 2>&1

  openssl x509 -req -in "$WORK/leaf.csr" -CA "$WORK/ca-cert.pem" -CAkey "$WORK/ca-key.pem" \
    -set_serial "0x$(openssl rand -hex 8)" -days 3650 -sha256 -extfile "$WORK/leaf-ext.cnf" \
    -out "$WORK/leaf-cert.pem" >/dev/null 2>&1

  openssl pkcs12 -export -inkey "$WORK/leaf-key.pem" -in "$WORK/leaf-cert.pem" -name tls-selfcheck-ecdsa \
    -passout "pass:$PASS" -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1 \
    -out "$WORK/$EC_NAME"

  test -s "$WORK/ca-cert.pem"
  test -s "$WORK/wrong-ca-cert.pem"
  test -s "$WORK/$EC_NAME"
  mv -f "$WORK/ca-cert.pem" "$HERE/$EC_CA_NAME"
  mv -f "$WORK/wrong-ca-cert.pem" "$HERE/$EC_WRONG_CA_NAME"
  mv -f "$WORK/$EC_NAME" "$HERE/$EC_NAME"
  echo "wrote $HERE/$EC_NAME, $HERE/$EC_CA_NAME and $HERE/$EC_WRONG_CA_NAME (ECDSA prime256v1; password is the check constant; do not reuse)"
else
  echo "kept the ECDSA fixtures in $HERE"
fi
