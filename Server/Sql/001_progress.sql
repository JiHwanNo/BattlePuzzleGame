-- 새 게임 테스트 DB에 소유자 권한으로 한 번 적용한다. 공개 API 스키마와 분리한다.
BEGIN;
CREATE SCHEMA puzzle_game;
REVOKE ALL ON SCHEMA puzzle_game FROM PUBLIC;

CREATE TABLE puzzle_game.progress (
    uid text PRIMARY KEY,
    revision bigint NOT NULL CHECK (revision > 0),
    state jsonb NOT NULL CHECK (jsonb_typeof(state) = 'object'),
    pending jsonb NOT NULL CHECK (jsonb_typeof(pending) = 'array'),
    gold numeric(20,0) GENERATED ALWAYS AS ((state #>> '{User,Gold}')::numeric) STORED NOT NULL,
    paid_gold numeric(20,0) GENERATED ALWAYS AS ((state #>> '{User,PaidGold}')::numeric) STORED NOT NULL,
    free_dia numeric(20,0) GENERATED ALWAYS AS ((state #>> '{User,FreeDia}')::numeric) STORED NOT NULL,
    paid_dia numeric(20,0) GENERATED ALWAYS AS ((state #>> '{User,PaidDia}')::numeric) STORED NOT NULL,
    CHECK (gold BETWEEN 0 AND 18446744073709551615 AND paid_gold BETWEEN 0 AND gold),
    CHECK (free_dia >= 0 AND paid_dia >= 0 AND free_dia + paid_dia <= 18446744073709551615)
);

CREATE TABLE puzzle_game.receipts (
    uid text NOT NULL REFERENCES puzzle_game.progress ON DELETE CASCADE,
    request_id uuid NOT NULL,
    revision bigint NOT NULL CHECK (revision > 0),
    digest text NOT NULL CHECK (length(digest) = 64),
    response jsonb NOT NULL CHECK (jsonb_typeof(response) = 'object'),
    PRIMARY KEY (uid, request_id),
    UNIQUE (uid, revision)
);

CREATE TABLE puzzle_game.history (
    uid text NOT NULL REFERENCES puzzle_game.progress ON DELETE CASCADE,
    revision bigint NOT NULL CHECK (revision > 0),
    record_id text,
    entry jsonb NOT NULL CHECK (jsonb_typeof(entry) = 'object'),
    PRIMARY KEY (uid, revision),
    UNIQUE (uid, record_id)
);
COMMIT;
