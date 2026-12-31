#!/usr/bin/env bash
# Builds the SQLCipher library used by the portable tests on Linux. Phones use Zetetic's own builds instead.
# Needs git, gcc and make. Output: native/lib/libsqlcipher.so. Sources stay in the gitignored native/obj folder.
set -euo pipefail

sqlcipher_commit=9c847bda1c2a24f1fdec634399529253163766fc   # v4.22.0
libtomcrypt_commit=7e7eb695d581782f04b24dc444cbfde86af59853 # v1.18.2
here="$(cd "$(dirname "$0")" && pwd)"
work="$here/obj/linux"

fetch() { # A commit id also verifies the content that arrives.
    git init -q "$work/$1"
    git -C "$work/$1" fetch -q --depth 1 "$2" "$3"
    git -C "$work/$1" checkout -q --force FETCH_HEAD
}
fetch sqlcipher https://github.com/sqlcipher/sqlcipher "$sqlcipher_commit"
fetch libtomcrypt https://github.com/libtom/libtomcrypt "$libtomcrypt_commit"

(cd "$work/sqlcipher" && ./configure --disable-tcl >/dev/null && make sqlite3.c >/dev/null)
mapfile -t crypto < <(tr -d '\r' < "$here/libtomcrypt-sources.txt")
mkdir -p "$here/lib"
cd "$work/libtomcrypt"
gcc -shared -fPIC -O2 -w -Wl,--no-undefined -o "$here/lib/libsqlcipher.so" \
    "$work/sqlcipher/sqlite3.c" "${crypto[@]}" -Isrc/headers \
    -DLTC_SOURCE -DSQLITE_HAS_CODEC -DSQLCIPHER_CRYPTO_LIBTOMCRYPT -DSQLITE_THREADSAFE=1 -DSQLITE_TEMP_STORE=2 \
    -DSQLITE_EXTRA_INIT=sqlcipher_extra_init -DSQLITE_EXTRA_SHUTDOWN=sqlcipher_extra_shutdown -lm
echo "Built $here/lib/libsqlcipher.so"
