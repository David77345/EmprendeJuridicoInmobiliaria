BEGIN;

CREATE TABLE security.account_recovery (
    user_account_id uuid PRIMARY KEY REFERENCES security.user_accounts(id),
    recovery_email varchar(254) NULL,
    verified_at timestamptz NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT ck_account_recovery_verified_email CHECK (verified_at IS NULL OR recovery_email IS NOT NULL)
);
CREATE UNIQUE INDEX uq_account_recovery_verified_email
    ON security.account_recovery(lower(recovery_email)) WHERE verified_at IS NOT NULL;

CREATE TABLE security.recovery_challenges (
    id uuid PRIMARY KEY,
    user_account_id uuid NOT NULL REFERENCES security.user_accounts(id),
    purpose varchar(30) NOT NULL CHECK (purpose IN ('VerifyEmail','PasswordReset','LocalReset')),
    code_hash char(64) NOT NULL,
    destination_email varchar(254) NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    expires_at timestamptz NOT NULL,
    consumed_at timestamptz NULL,
    attempts integer NOT NULL DEFAULT 0 CHECK (attempts BETWEEN 0 AND 5),
    delivery_status varchar(20) NOT NULL CHECK (delivery_status IN ('NotRequired','Pending','Sent','Failed')),
    CONSTRAINT ck_recovery_challenge_expiry CHECK (expires_at > created_at)
);
CREATE INDEX ix_recovery_challenges_user_created
    ON security.recovery_challenges(user_account_id,created_at DESC);

COMMIT;
