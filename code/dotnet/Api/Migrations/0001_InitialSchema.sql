-- Baseline: the schema as it was before DbUp, when each repository created its own table and
-- added missing columns on startup. IF NOT EXISTS so it is a no-op on databases created that
-- way, and only gets recorded in SchemaVersions there.

CREATE TABLE IF NOT EXISTS Users (
    UserId TEXT NOT NULL PRIMARY KEY,
    HeightInCm INTEGER NOT NULL,
    IsAdmin INTEGER NOT NULL DEFAULT 0,
    WithingsEnabled INTEGER NOT NULL DEFAULT 0
);

-- One row per "manager manages managed" pair, set by an admin.
CREATE TABLE IF NOT EXISTS Manages (
    ManagerUserId TEXT NOT NULL,
    ManagedUserId TEXT NOT NULL,
    PRIMARY KEY (ManagerUserId, ManagedUserId)
);

CREATE TABLE IF NOT EXISTS Weights (
    WeightId TEXT NOT NULL PRIMARY KEY,
    UserId TEXT NOT NULL,
    Date TEXT NOT NULL,
    Weight TEXT NOT NULL,
    Deleted INTEGER NOT NULL DEFAULT 0,
    Comment TEXT,
    Important INTEGER NOT NULL DEFAULT 0,
    FatKg TEXT,
    BoneKg TEXT
);

-- Each user's Withings tokens (Integrations/Withings). Not part of backup/restore.
CREATE TABLE IF NOT EXISTS WithingsTokens (
    UserId TEXT NOT NULL PRIMARY KEY,
    WithingsUserId TEXT NOT NULL,
    AccessToken TEXT NOT NULL,
    RefreshToken TEXT NOT NULL,
    ExpiresAt TEXT NOT NULL
);

-- IF NOT EXISTS skips a table that lacks newer columns. Reading them makes this script fail on
-- such a database, instead of recording it as up to date. To fix one, start the last version
-- before DbUp (a1980b1) on it once: that adds them. Keep this as one SELECT, at the end:
-- Microsoft.Data.Sqlite ignores errors in anything after a script's first SELECT.
SELECT Users.IsAdmin, Users.WithingsEnabled,
    Weights.Comment, Weights.Important, Weights.FatKg, Weights.BoneKg
FROM Users, Weights LIMIT 0;
