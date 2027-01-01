-- 001_progress.sql 설치 후 한 번만 적용한다. 구 DB의 인증 정보 이전 전에는 서버가 시작되지 않는다.
BEGIN;
CREATE SEQUENCE puzzle_game.account_versions MAXVALUE 9007199254740991;
CREATE TABLE puzzle_game.accounts (
    uid text PRIMARY KEY,
    nickname text NOT NULL CHECK (length(nickname) > 0),
    is_dev boolean NOT NULL,
    version bigint NOT NULL DEFAULT nextval('puzzle_game.account_versions'),
    refresh_hash text UNIQUE CHECK (refresh_hash ~ '^[0-9A-F]{64}$'),
    google_subject text UNIQUE CHECK (length(google_subject) > 0),
    apple_subject text UNIQUE CHECK (length(apple_subject) > 0),
    apple_grant text,
    deleting boolean NOT NULL DEFAULT false,
    buckets text[] NOT NULL DEFAULT '{}',
    has_progress boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now(),
    CHECK ((is_dev AND uid ~ '^[a-zA-Z0-9_-]{1,64}$' AND refresh_hash IS NULL
            AND google_subject IS NULL AND apple_subject IS NULL AND apple_grant IS NULL AND NOT deleting)
        OR (NOT is_dev AND uid ~ '^g[.][0-9a-f]{32}$'
            AND (deleting OR refresh_hash IS NOT NULL OR google_subject IS NOT NULL OR apple_subject IS NOT NULL))),
    CHECK (NOT deleting OR refresh_hash IS NULL)
);
-- 001 단독으로 사용했던 DB의 기존 행은 인증 정보 이전 후 검증한다.
ALTER TABLE puzzle_game.progress ADD CONSTRAINT progress_owner
    FOREIGN KEY (uid) REFERENCES puzzle_game.accounts(uid) ON DELETE CASCADE NOT VALID;
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM puzzle_game.progress) THEN
        ALTER TABLE puzzle_game.progress VALIDATE CONSTRAINT progress_owner;
    END IF;
END $$;

-- 계정 정리 후에도 감사 이력을 보존한다. 대상 UID와 제공자 식별자를 원문으로 남기지 않는다.
CREATE TABLE puzzle_game.admin_audit (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    target text NOT NULL CHECK (length(target) = 12),
    actor text NOT NULL CHECK (length(actor) BETWEEN 1 AND 64),
    reason text NOT NULL CHECK (length(reason) BETWEEN 2 AND 120),
    created_at timestamptz NOT NULL DEFAULT now()
);
COMMIT;
