using System.Collections.Frozen;
using Nestor.Db.Helpers;
using Nestor.Db.LiteDb.Helpers;
using Nestor.Db.Models;
using Turtle.Contract.Helpers;
using Turtle.Contract.Models;
using Turtle.Contract.Services;
using Turtle.Db.Services;
using Zeus.Helpers;

DefaultBsonDocument.AddDefaultBsonDocument(
    nameof(CredentialEntity),
    i => new CredentialEntity { Id = i }.ToBsonDocument()
);

var key = 0;
var migration = new Dictionary<int, SqlQuery>();

foreach (var (_, value) in SqliteMigration.Migrations)
{
    migration.Add(++key, value);
}

foreach (var (_, value) in TurtleMigration.Migrations)
{
    migration.Add(++key, value);
}

foreach (var (_, value) in IdempotenceMigration.Migrations)
{
    migration.Add(++key, value);
}

await WebApplication
    .CreateBuilder(args)
    .CreateAndRunZeusApp<
        ICredentialService,
        CredentialAdoDbService,
        TurtleGetRequest,
        TurtlePostRequest,
        TurtleGetResponse,
        TurtlePostResponse
    >(
        migration.ToFrozenDictionary(),
        "Turtle",
        builder => builder.Services.AddSingleton(TurtleJsonContext.Default.Options)
    );
