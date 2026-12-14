-- データソース Main (SQLite) の表: ログインするユーザー・タスク・一時ファイル
-- ユーザーのパスワードはユーザー識別名と同じ (admin / admin・yamada / yamada など)。
-- slack_member_id = Slack のメンバー ID (タスクの担当者になったときに DM を送る宛先)。値はモック (Source/Slack.Mock/mock-data.json) の利用者。
-- admin・tanaka・kato は空: tanaka はメールアドレスがモックの利用者と同じ (設定 Slack:LookupByEmail が true ならメールアドレスで引いて送る)、kato はモックにいない
CREATE TABLE app_users (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    user_name TEXT NOT NULL UNIQUE,
    name TEXT,
    email TEXT,
    slack_member_id TEXT,
    hash TEXT NOT NULL,
    salt TEXT NOT NULL,
    session_stamp TEXT
);

CREATE TABLE tasks (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    title TEXT NOT NULL,
    assignee_id INTEGER REFERENCES app_users (id),
    body TEXT
);

CREATE TABLE temporary_files (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    guid TEXT NOT NULL,
    created_date_time TEXT NULL
);

INSERT INTO app_users (id, user_name, name, email, slack_member_id, hash, salt) VALUES
(1, 'admin', '管理者', 'admin@example.com', NULL, 'pACEijZaYzQvv4J8jZaHg3LJCpbI7Af2RYX9EcdTLfI=', 'bCTMwADOfasmFTmcGRBWg/G7nEvUHq5BXQ9qKa7ejVo='),
(2, 'yamada', '山田 太郎', 'taro.yamada@example.com', 'U0MOCK001', 'edIoyQwNaGQFsQ3e7tkfJ8GgcSjbz1ThmTOjhieNRcg=', 'xgCZ+x+VmZAExD7PRY24WLVrNKvH7gsYO7Khhhg17NQ='),
(3, 'sato', '佐藤 花子', 'hanako.sato@example.com', 'U0MOCK002', 'ere32YuXoJoH414r8UwXTHdI20+Kwpb2vEkULE05Lrw=', 'kb/mm86PBn5SRohHd5G0OHYhONFpdV5TffMzqEjvpxE='),
(4, 'suzuki', '鈴木 一郎', 'ichiro.suzuki@example.com', 'U0MOCK003', 'CSGQPbBDII+I5rE0TvZc96rQDu7USGeKtHIZbsEj6KM=', 'pjBkhvbAgnnraGQkEtlj1XwksjTnNjE4pmEWxAC/aM0='),
(5, 'tanaka', '田中 次郎', 'jiro.tanaka@example.com', NULL, 'ShRHtlAbSelgpGuxmFDeKqh4tooX9fU0JbmWkGaXhZo=', 'rzcZqxMZgWi0rBRKk6h29P5CZzyxudxgG+YwAs6xhy4='),
(6, 'kato', '加藤 三郎', 'saburo.kato@example.com', NULL, 'ihXlZd6GLLf6xyA+6P86dKldw+WiFxaEpEmDy5Vhe1o=', 'UtRhjaksUXnKTQQlCGpvy/qABP1B7wyUELILL8OmG0k=');
