SHELL := /bin/bash

COMPOSE ?= docker compose
SHARD_HOSTS ?= $(filter postgres-shard-%,$(shell $(COMPOSE) config --services))

SQL_DIR := /flyway/scripts
PERMISSIONS_DIR := $(SQL_DIR)/shared/permissions

.DEFAULT_GOAL := help

.PHONY: help migrate seed db-reset db-fresh db-bootstrap \
        minio-reset minio-seed minio-fresh fresh \
        confirm-reset

help:
	@echo "Available commands:"
	@echo "  make migrate     - Apply database migrations"
	@echo "  make seed        - Apply database seeds"
	@echo "  make db-reset    - Reset database schemas"
	@echo "  make db-fresh    - Reset, migrate and seed databases"
	@echo "  make db-bootstrap - Initialize database roles"
	@echo "  make minio-reset - Clear MinIO buckets"
	@echo "  make minio-seed  - Initialize and seed MinIO"
	@echo "  make minio-fresh - Reset and seed MinIO"
	@echo "  make fresh       - Reset databases and MinIO"

migrate: db-bootstrap
	@set -eu; \
	databases=$$($(COMPOSE) exec -T postgres sh -ec \
		': "$${DATABASES:?DATABASES is required}"; printf "%s" "$$DATABASES" | tr "," " "'); \
	for db in $$databases; do \
		echo "Migrating $$db"; \
		$(COMPOSE) run --rm -T flyway \
			-url="jdbc:postgresql://postgres:5432/$$db" \
			-locations="filesystem:$(SQL_DIR)/$$db/migrations,filesystem:$(PERMISSIONS_DIR)" \
			migrate; \
	done; \
	for host in $(SHARD_HOSTS); do \
		echo "Migrating $$host/identity_db"; \
		$(COMPOSE) run --rm -T flyway \
			-url="jdbc:postgresql://$$host:5432/identity_db" \
			-locations="filesystem:$(SQL_DIR)/identity_db/migrations,filesystem:$(PERMISSIONS_DIR)" \
			migrate; \
	done

seed:
	@set -eu; \
	databases=$$($(COMPOSE) exec -T postgres sh -ec \
		': "$${DATABASES:?DATABASES is required}"; printf "%s" "$$DATABASES" | tr "," " "'); \
	for db in $$databases; do \
        if [ ! -d "infra/postgres/$$db/seeds" ]; then \
            echo "Skipping $$db: no seeds"; \
            continue; \
        fi; \
		echo "Seeding $$db"; \
		$(COMPOSE) run --rm -T flyway \
			-url="jdbc:postgresql://postgres:5432/$$db" \
			-locations="filesystem:$(SQL_DIR)/$$db/seeds" \
			-table=flyway_seed_history \
			-baselineOnMigrate=true \
			-baselineVersion=0 \
			migrate; \
	done

confirm-reset:
	@if [ "$(CONFIRM)" != "yes" ]; then \
		echo "WARNING: This operation deletes data."; \
		echo "Run again with CONFIRM=yes"; \
		exit 1; \
	fi

db-reset: confirm-reset
	$(COMPOSE) exec -T postgres sh -ec '\
		: "$${DATABASES:?DATABASES is required}"; \
		for db in $$(printf "%s" "$$DATABASES" | tr "," " "); do \
			echo "Resetting $$db"; \
			psql -v ON_ERROR_STOP=1 \
				-U "$$POSTGRES_USER" \
				-d "$$db" \
				-c "DROP SCHEMA public CASCADE; CREATE SCHEMA public;"; \
		done'
	@set -eu; \
	for host in $(SHARD_HOSTS); do \
		echo "Resetting $$host/identity_db"; \
		$(COMPOSE) exec -T $$host sh -ec '\
			psql -v ON_ERROR_STOP=1 \
				-U "$$POSTGRES_USER" \
				-d identity_db \
				-c "DROP SCHEMA public CASCADE; CREATE SCHEMA public;"'; \
	done

db-fresh: confirm-reset
	$(MAKE) db-reset
	$(MAKE) migrate
	$(MAKE) seed

minio-reset: confirm-reset
	$(COMPOSE) run --rm -T --entrypoint /bin/sh minio_init -ec '\
		mc alias set local http://minio:9000 \
			"$$MINIO_ROOT_USER" "$$MINIO_ROOT_PASSWORD"; \
		for bucket in default-avatars avatars chat-files vault temp time-capsules; do \
			echo "Clearing $$bucket"; \
			mc mb --ignore-existing "local/$$bucket"; \
			mc rm --recursive --force --incomplete "local/$$bucket"; \
			mc rm --recursive --force --versions "local/$$bucket"; \
		done'

minio-seed:
	$(COMPOSE) run --rm -T minio_init

minio-fresh: confirm-reset
	$(MAKE) minio-reset
	$(MAKE) minio-seed

fresh: confirm-reset
	$(MAKE) db-fresh
	$(MAKE) minio-fresh
	@echo "Infrastructure reset completed successfully."

db-bootstrap:
	@set -eu; \
	for host in postgres $(SHARD_HOSTS); do \
		echo "Bootstrapping $$host"; \
		$(COMPOSE) exec -T "$$host" sh -ec '\
			: "$${DB_PASSWORD:?DB_PASSWORD is required}"; \
			: "$${SHARD_MANAGER_PASSWORD:?SHARD_MANAGER_PASSWORD is required}"; \
			exec psql -X -v ON_ERROR_STOP=1 \
				-U "$$POSTGRES_USER" \
				-d postgres' \
			< infra/postgres/init/001_create_roles.sql; \
	done
