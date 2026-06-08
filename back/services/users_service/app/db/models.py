from datetime import datetime

from sqlalchemy import Boolean, DateTime, ForeignKey, Integer, LargeBinary, String, Text, func, \
    UniqueConstraint, false
from sqlalchemy.dialects.postgresql import INET
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.db import Base


# v1
class User(Base):
    __tablename__ = "users"

    user_id: Mapped[int] = mapped_column(Integer, primary_key=True, index=True, autoincrement=True)
    name: Mapped[str | None] = mapped_column(String(64), nullable=True)
    phone_hash: Mapped[str | None] = mapped_column(String, unique=True, nullable=True)
    phone_enc: Mapped[bytes | None] = mapped_column(LargeBinary, nullable=True)
    img: Mapped[str | None] = mapped_column(String(512), nullable=True)
    is_admin: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    is_blocked: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        onupdate=func.now(),
        nullable=False,
    )
    updated_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )

    auth_challenges: Mapped[list["AuthChallenges"]] = relationship(
        back_populates="user",
        cascade="all, delete-orphan"
    )
    account_providers: Mapped[list["UserAccountProvider"]] = relationship(
        back_populates="user",
        cascade="all, delete-orphan"
    )
    registration_sessions: Mapped[list["RegistrationSessions"]] = relationship(
        back_populates="user",
        cascade="all, delete-orphan"
    )
    user_recovery_keys: Mapped["UserRecoveryKeys | None"] = relationship(
        back_populates="user",
        cascade="all, delete-orphan",
        uselist=False,
    )


# v2
class Provider(Base):
    __tablename__ = "providers"

    code: Mapped[str] = mapped_column(String(20), primary_key=True)
    name: Mapped[str] = mapped_column(String(50), nullable=False, unique=True)

# v3
class UserRecoveryKeys(Base):
    __tablename__ = "user_recovery_keys"
    user_id: Mapped[int] = mapped_column(
        ForeignKey("users.user_id", ondelete="CASCADE"),
        nullable=False,
        primary_key=True,
    )
    salt: Mapped[bytes] = mapped_column(LargeBinary, nullable=False)
    encrypted_master_key: Mapped[bytes] = mapped_column(LargeBinary, nullable=False)
    nonce: Mapped[bytes] = mapped_column(LargeBinary, nullable=False)
    tag: Mapped[bytes] = mapped_column(LargeBinary, nullable=False)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )
    user: Mapped["User"] = relationship(
        back_populates="user_recovery_keys"
    )

# v5
class UserAccountProvider(Base):
    __tablename__ = "user_account_provider"
    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True, unique=True)
    user_id: Mapped[int] = mapped_column(
        ForeignKey("users.user_id", ondelete="CASCADE"),
        nullable=False,
    )
    provider: Mapped[str] = mapped_column(
        String(20),
        ForeignKey("providers.code", ondelete="CASCADE"),
        nullable=False
    )
    provider_user_id: Mapped[str] = mapped_column(String(255), nullable=False)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )
    user: Mapped["User"] = relationship(back_populates="account_providers")
    provider_rel: Mapped["Provider"] = relationship("Provider")

# v6
class AppVersions(Base):
    __tablename__ = "app_versions"
    __table_args__ = (
        UniqueConstraint(
            "platform",
            "app_version",
            name="uq_app_versions_platform_version",
        ),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    platform: Mapped[str] = mapped_column(String(32), nullable=False)
    app_version: Mapped[str] = mapped_column(String(32), nullable=False)
    backend_version: Mapped[str] = mapped_column(String(32), nullable=False, index=True)
    is_force_update: Mapped[bool] = mapped_column(Boolean, nullable=False, default=False)
    dev_release_notes: Mapped[str | None] = mapped_column(Text, nullable=True)
    user_release_notes: Mapped[str | None] = mapped_column(Text, nullable=True)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )

# v7
class AuthChallenges(Base):
    __tablename__ = "auth_challenges"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    user_id: Mapped[int] = mapped_column(
        ForeignKey("users.user_id", ondelete="CASCADE"),
        nullable=False,
        index=True,
    )
    device_id: Mapped[str] = mapped_column(String(255), unique=True, nullable=False)
    code: Mapped[str] = mapped_column(String(32), nullable=False, index=True)
    failed_attempts: Mapped[int | None] = mapped_column(Integer, nullable=True)
    expires_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), nullable=False)
    consumed_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )

    user: Mapped["User"] = relationship(back_populates="auth_challenges")

# v8
class BackendErrors(Base):
    __tablename__ = "backend_errors"

    code: Mapped[str] = mapped_column(String(32), primary_key=True)
    http_status: Mapped[int] = mapped_column(Integer, nullable=False)

# v9
class BackendErrorsLocalization(Base):
    __tablename__ = "backend_errors_localization"
    __table_args__ = (
        UniqueConstraint(
            "code",
            "language",
            name="uq_code_language",
        ),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    code: Mapped[str] = mapped_column(
        ForeignKey("backend_errors.code", ondelete="CASCADE"),
        nullable=False,
    )
    language: Mapped[str] = mapped_column(String(3), nullable=False)
    message: Mapped[str | None] = mapped_column(String(255), nullable=True)


# v10
class RegistrationSessions(Base):
    __tablename__ = "registration_sessions"
    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    device_id: Mapped[str] = mapped_column(String(255), nullable=False, index=True)
    user_id: Mapped[int] = mapped_column(
        ForeignKey("users.user_id", ondelete="CASCADE"),
        nullable=False,
        index=True,
    )
    public_key: Mapped[str | None] = mapped_column(Text, nullable=True)
    session: Mapped[str | None] = mapped_column(String(255), unique=True, nullable=True)
    ip: Mapped[str] = mapped_column(INET, nullable=False)
    language: Mapped[str] = mapped_column(String(3), nullable=False)
    provider: Mapped[str] = mapped_column(
        String(20),
        ForeignKey("providers.code", ondelete="CASCADE"),
        nullable=False
    )
    app_version: Mapped[str | None] = mapped_column(String(32), nullable=True, index=True)
    device_name: Mapped[str | None] = mapped_column(String(32), nullable=True)
    platform: Mapped[str | None] = mapped_column(String(32), nullable=True, index=True)
    is_verified: Mapped[bool] = mapped_column(Boolean, nullable=False, default=False)
    expires_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), nullable=False, index=True)
    revoked_at: Mapped[datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )


    user: Mapped["User"] = relationship(back_populates="registration_sessions")
    provider_rel: Mapped["Provider"] = relationship("Provider")

# v11
class DevicePushTokens(Base):
    __tablename__ = "device_push_tokens"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    user_id: Mapped[int] = mapped_column(
        ForeignKey("users.user_id", ondelete="CASCADE"),
        nullable=False,
        index=True,
    )
    registration_session_id: Mapped[int] = mapped_column(
        ForeignKey("registration_sessions.id", ondelete="CASCADE"),
        nullable=False,
    )
    device_id: Mapped[str] = mapped_column(String(255), nullable=False)
    platform: Mapped[str] = mapped_column(String(10), nullable=False)
    push_token: Mapped[str] = mapped_column(Text, nullable=False, unique=True)
    is_active: Mapped[bool] = mapped_column(Boolean, nullable=False, default=True)
    last_seen_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )

# v12
class UserEventLogs(Base):
    __tablename__ = "user_event_logs"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    user_id: Mapped[int | None] = mapped_column(
        ForeignKey("users.user_id", ondelete="CASCADE"),
        nullable=True,
        index=True
    )
    session_id: Mapped[int | None] = mapped_column(
        ForeignKey("registration_sessions.id", ondelete="CASCADE"),
        nullable=True,
        index=True
    )
    event: Mapped[str] = mapped_column(String(255), nullable=False, index=True)
    request_method: Mapped[str] = mapped_column(String(16), nullable=False)
    request_path: Mapped[str] = mapped_column(String(255), nullable=False)
    ip_address: Mapped[str] = mapped_column(INET, nullable=False, index=True)
    country_code: Mapped[str | None] = mapped_column(String(3), nullable=True)
    is_proxy: Mapped[bool | None] = mapped_column(Boolean, nullable=True, default=False)
    status_code: Mapped[int | None] = mapped_column(Integer, nullable=True)
    device_id: Mapped[str | None] = mapped_column(String(255), nullable=True, index=True)
    platform: Mapped[str | None] = mapped_column(String(10), nullable=True)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )

# 13
class DeviceTransfer(Base):
    __tablename__ = 'device_transfer'

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    device_id: Mapped[str] = mapped_column(String(255), nullable=False)
    user_id: Mapped[int | None] = mapped_column(
        ForeignKey("users.user_id", ondelete="CASCADE"),
        nullable=True,
        index=True
    )
    code: Mapped[str] = mapped_column(String(22), nullable=False, unique=True)
    language: Mapped[str] = mapped_column(String(3), nullable=False)
    public_key: Mapped[str] = mapped_column(Text, nullable=False)
    salt: Mapped[bytes | None] = mapped_column(LargeBinary, nullable=True)
    encrypted_master_key: Mapped[bytes | None] = mapped_column(LargeBinary, nullable=True)
    nonce: Mapped[bytes | None] = mapped_column(LargeBinary, nullable=True)
    tag: Mapped[bytes | None] = mapped_column(LargeBinary, nullable=True)
    expires_at: Mapped[datetime] = mapped_column(DateTime(timezone=True), nullable=False, index=True)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True),
        server_default=func.now(),
        nullable=False,
    )
