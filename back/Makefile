SHELL := /bin/bash

COMPOSE ?= docker compose

.DEFAULT_GOAL := help

.PHONY: help migrate seed db-reset db-fresh \
        minio-reset minio-seed minio-fresh fresh \
        confirm-reset

help:
	@echo   Available commands:
	@echo   make migrate     - Apply database migrations
	@echo   make seed        - Apply database seeds
	@echo   make db-reset    - Reset database schemas
	@echo   make db-fresh    - Reset, migrate and seed databases
	@echo   make minio-reset - Clear MinIO buckets
	@echo   make minio-seed  - Initialize and seed MinIO
	@echo   make minio-fresh - Reset and seed MinIO
	@echo   make fresh       - Reset databases and MinIO

migrate:
	@set -eu; \
	for db in $$( $(COMPOSE) exec -T postgres sh -c \
		'printf "%s" "$$DATABASES" | tr "," " "' ); do \
		echo "Migrating $$db"; \
		$(COMPOSE) run --rm -T flyway \
			-url="jdbc:postgresql://postgres:5432/$$db" \
			-locations="filesystem:/flyway/scripts/$$db/migrations,filesystem:/flyway/scripts/shared/permissions" \
			migrate; \
	done

seed:
	@set -eu; \
	for db in $$( $(COMPOSE) exec -T postgres sh -c \
		'printf "%s" "$$DATABASES" | tr "," " "' ); do \
		echo "Seeding $$db"; \
		$(COMPOSE) run --rm -T flyway \
			-url="jdbc:postgresql://postgres:5432/$$db" \
			-locations="filesystem:/flyway/scripts/$$db/seeds" \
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

fresh: confirm-reset
	$(MAKE) db-fresh
	$(MAKE) minio-fresh
	@echo "Infrastructure reset completed successfully."

fresh: confirm-reset
	$(MAKE) db-reset
	$(MAKE) migrate
	$(MAKE) seed
	$(MAKE) minio-reset
	$(MAKE) minio-seed
	@echo "Infrastructure reset completed successfully."

db-fresh: confirm-reset
	$(MAKE) db-reset
	$(MAKE) migrate
	$(MAKE) seed