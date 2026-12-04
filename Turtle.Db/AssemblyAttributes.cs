using Nestor.Db.LiteDb.Models;
using Nestor.Db.Models;
using Turtle.Contract.Models;

[assembly: LiteDb(typeof(CredentialEntity), nameof(CredentialEntity.Id), false)]
[assembly: LiteDbSourceEntity(typeof(CredentialEntity), nameof(CredentialEntity.Id))]
[assembly: Ado(typeof(CredentialEntity), nameof(CredentialEntity.Id), false)]
[assembly: AdoSourceEntity(typeof(CredentialEntity), nameof(CredentialEntity.Id))]
