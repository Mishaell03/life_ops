# Contributing to LifeOps

Start with the [architecture](docs/architecture.md), [backend setup](back/README.md) and [development guide](back/docs/development.md). This guide describes proposed contribution conventions for the pre-alpha stage; it does not grant additional license rights or establish a support commitment.

## Changes

1. Describe the problem and intended behavior before making a broad architectural change.
2. Keep changes scoped to one feature or fix. Preserve existing naming, dependency injection and database conventions.
3. Add tests for changed behavior, especially routing, authorization and data integrity.
4. Document configuration changes in the relevant example file; never commit live credentials or local MMDB datasets.
5. Report what you actually tested and which failure paths remain untested.
6. Update documentation and submit a focused pull request for review.

Use descriptive commit messages, such as `feat(sharding): automate bucket migration lifecycle` or `fix(infrastructure): automate database role bootstrapping`.

## Database changes

Development databases may be disposable. Existing versioned SQL may be edited only while the project explicitly permits resetting affected development schemas. For persistent environments, never rewrite an applied versioned migration; introduce a new migration and plan a compatible rollout. See [database lifecycle](back/docs/databases.md).

## Security

Do not include secrets, raw tokens, real user records or private logs in public issues or pull requests. Follow the [security notes](docs/security.md); use an established private maintainer contact for vulnerability reports once one has been published.
