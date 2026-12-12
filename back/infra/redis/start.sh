#!/bin/sh
set -eu

: "${REDIS_PASSWORD:?REDIS_PASSWORD is required}"
umask 077
acl_file=$(mktemp /tmp/lifeops-redis-acl.XXXXXX)
admin_hash=$(printf '%s' "$REDIS_PASSWORD" | sha256sum | cut -d ' ' -f 1)
printf 'user default on #%s ~* &* +@all\n' "$admin_hash" > "$acl_file"

# Keep the bot disabled unless an independent password is configured.
if [ -n "${BOT_REDIS_PASSWORD:-}" ]; then
    if [ "$BOT_REDIS_PASSWORD" = "$REDIS_PASSWORD" ]; then
        echo 'The Telegram Redis password must differ from the default password.' >&2
        exit 1
    fi
    bot_hash=$(printf '%s' "$BOT_REDIS_PASSWORD" | sha256sum | cut -d ' ' -f 1)
    printf 'user lifeops_telegram on #%s ~auth:tg:* -@all +ping +select +client|setinfo +eval +exists +ttl +pttl +time +zremrangebyscore +zcard +zrange +zadd +hset +expire +set +hget +del\n' "$bot_hash" >> "$acl_file"
else
    printf 'user lifeops_telegram off -@all\n' >> "$acl_file"
fi

# The official entrypoint drops privileges when starting redis-server.
if [ "$(id -u)" = '0' ]; then
    chown redis:redis "$acl_file"
fi
exec /usr/local/bin/docker-entrypoint.sh redis-server /usr/local/etc/redis/redis.conf --aclfile "$acl_file"
