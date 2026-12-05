using System.Collections.Frozen;
using Nestor.Db.Models;

namespace Turtle.Contract.Helpers
{
    public static class TurtleMigration
    {
        public static readonly FrozenDictionary<string, SqlQuery> Migrations;

        static TurtleMigration()
        {
            Migrations = new Dictionary<string, SqlQuery>
            {
                {
                    "0000_00_00_06_01",
                    @"
CREATE TABLE IF NOT EXISTS Credentials (
    Id TEXT PRIMARY KEY NOT NULL,
    Name TEXT NOT NULL CHECK(length(Name) <= 255),
    Login TEXT NOT NULL CHECK(length(Login) <= 255),
    Key TEXT NOT NULL CHECK(length(Key) <= 255),
    IsAvailableUpperLatin INTEGER NOT NULL CHECK (IsAvailableUpperLatin IN (0, 1)),
    IsAvailableLowerLatin INTEGER NOT NULL CHECK (IsAvailableLowerLatin IN (0, 1)),
    IsAvailableNumber INTEGER NOT NULL CHECK (IsAvailableNumber IN (0, 1)),
    IsAvailableSpecialSymbols INTEGER NOT NULL CHECK (IsAvailableSpecialSymbols IN (0, 1)),
    CustomAvailableCharacters TEXT NOT NULL CHECK(length(Regex) <= 1000),
    Length INTEGER NOT NULL,
    Regex TEXT NOT NULL CHECK(length(Regex) <= 255),
    Type INTEGER NOT NULL,
    OrderIndex INTEGER NOT NULL,
    ParentId TEXT,
    -- Optional: Foreign key constraint for self-referencing ParentId
    FOREIGN KEY (ParentId) REFERENCES Credentials (Id)
);
"
                },
                {
                    "0000_00_00_06_02",
                    "ALTER TABLE Credentials ADD COLUMN IsBookmark INTEGER NOT NULL CHECK (IsBookmark IN (0, 1)) DEFAULT 0;"
                },
                {
                    "0000_00_00_06_03",
                    "ALTER TABLE Credentials ADD COLUMN Link TEXT NOT NULL CHECK(length(Link) <= 1000) DEFAULT '';"
                },
            }.ToFrozenDictionary();
        }
    }
}
