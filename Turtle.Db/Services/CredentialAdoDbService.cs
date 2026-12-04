using System.Collections.Frozen;
using System.Data.Common;
using System.Runtime.CompilerServices;
using Gaia.Helpers;
using Gaia.Models;
using Gaia.Services;
using Microsoft.Extensions.Logging;
using Nestor.Db.Helpers;
using Nestor.Db.Services;
using Turtle.Contract.Helpers;
using Turtle.Contract.Models;
using Turtle.Contract.Services;

namespace Turtle.Db.Services;

public sealed class CredentialAdoDbService
    : AdoDbService<TurtleGetRequest, TurtlePostRequest, TurtleGetResponse, TurtlePostResponse>,
        ICredentialDbService,
        ICredentialDbCache
{
    public CredentialAdoDbService(IAdoDatabaseFactory factory, ILoggerFactory logger)
        : base(factory, logger.CreateLogger<CredentialAdoDbService>()) { }

    public override ConfiguredValueTaskAwaitable<Result<TurtleGetResponse>> GetAsync(
        TurtleGetRequest request,
        CancellationToken ct
    )
    {
        return GetCore(request, ct).ConfigureAwait(false);
    }

    public ConfiguredValueTaskAwaitable UpdateAsync(TurtlePostRequest source, CancellationToken ct)
    {
        return TaskHelper.ConfiguredCompletedTask;
    }

    public ConfiguredValueTaskAwaitable UpdateAsync(TurtleGetResponse source, CancellationToken ct)
    {
        return TaskHelper.ConfiguredCompletedTask;
    }

    protected override ConfiguredValueTaskAwaitable ExecuteAsync(
        Guid idempotentId,
        TurtlePostResponse response,
        TurtlePostRequest request,
        CancellationToken ct
    )
    {
        return ExecuteCore(response, request, ct).ConfigureAwait(false);
    }

    private async ValueTask ExecuteCore(
        TurtlePostResponse response,
        TurtlePostRequest request,
        CancellationToken ct
    )
    {
        var edits = new AutoDictionary<Guid, EditCredentialEntity>();
        var database = await Factory.CreateAsync(ct);
        var changeOrders = request.ChangeOrders;
        var validationErrors = response.ValidationErrors;

        await database.ExecuteAsync(
            async command =>
            {
                await CreateAsync(command, request.CreateCredentials, ct).ConfigureAwait(false);
                Edit(request.Edits, edits);
                await UpdateChangeOrderAsync(command, changeOrders, validationErrors, edits, ct);
                var items = edits.ToItemsArray();

                await command.ExecuteNonQueryAsync(
                    items
                        .Select(x => x.Id.CreateUpdateCredentialsQuery(x.GetUpdateProperties()))
                        .ToArray(),
                    ct
                );

                await DeleteAsync(command, request.DeleteIds, ct);

                return TaskHelper.ConfiguredCompletedTask;
            },
            ct
        );
    }

    private async ValueTask<Result<TurtleGetResponse>> GetCore(
        TurtleGetRequest request,
        CancellationToken ct
    )
    {
        var database = await Factory.CreateAsync(ct);

        return await database.ExecuteAsync(
            async command =>
            {
                var credentials = await command
                    .ReadCredentialsAsync(CredentialsExt.SelectQuery, ct)
                    .ToArrayAsync();

                var response = CreateResponse(request, credentials);

                return response;
            },
            ct
        );
    }

    private void AddParents(
        TurtleGetResponse response,
        Guid rootId,
        FrozenDictionary<Guid, CredentialEntity> credentials
    )
    {
        var credential = credentials[rootId].ToCredential();
        response.Parents.Add(rootId, [credential]);

        if (credential.ParentId is null)
        {
            return;
        }

        AddParents(response, rootId, credential.ParentId.Value, credentials);
    }

    private void AddParents(
        TurtleGetResponse response,
        Guid rootId,
        Guid parentId,
        FrozenDictionary<Guid, CredentialEntity> credentials
    )
    {
        var credential = credentials[parentId].ToCredential();
        response.Parents[rootId].Add(credential);

        if (credential.ParentId is null)
        {
            return;
        }

        AddParents(response, rootId, credential.ParentId.Value, credentials);
    }

    private TurtleGetResponse CreateResponse(
        TurtleGetRequest request,
        CredentialEntity[] credentials
    )
    {
        var response = new TurtleGetResponse();
        var dictionary = credentials.ToDictionary(x => x.Id).ToFrozenDictionary();
        var roots = dictionary.Values.Where(x => x.ParentId is null).ToArray();

        if (request.IsGetBookmarks)
        {
            response.Bookmarks = dictionary
                .Values.Where(x => x.IsBookmark)
                .Select(x => x.ToCredential())
                .ToArray();
        }

        if (request.IsGetSelectors)
        {
            response.Selectors = roots
                .SelectAsSpan(x => new CredentialSelector
                {
                    Item = x.ToCredential(),
                    Children = GetToDoSelectorItems(credentials, x.Id).ToArray(),
                })
                .ToArray();
        }

        if (request.IsGetRoots)
        {
            response.Roots = roots.SelectAsSpan(x => x.ToCredential()).ToArray();
        }

        foreach (var id in request.GetChildrenIds)
        {
            response.Children.Add(
                id,
                credentials.Where(y => y.ParentId == id).Select(x => x.ToCredential()).ToList()
            );
        }

        foreach (var id in request.GetParentsIds)
        {
            AddParents(response, id, dictionary);
            response.Parents[id].Reverse();
        }

        return response;
    }

    private CredentialSelector[] GetToDoSelectorItems(CredentialEntity[] items, Guid id)
    {
        var children = items.Where(x => x.ParentId == id).OrderBy(x => x.OrderIndex).ToArray();

        var result = new CredentialSelector[children.Length];

        for (var i = 0; i < children.Length; i++)
        {
            result[i] = new()
            {
                Item = children[i].ToCredential(),
                Children = GetToDoSelectorItems(items, children[i].Id),
            };
        }

        return result;
    }

    private async ValueTask DeleteAsync(DbCommand command, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0)
        {
            return;
        }

        await command.ExecuteNonQueryAsync(ids.CreateDeleteCredentialsQuery(), ct);
    }

    private void Edit(EditCredential[] edits, AutoDictionary<Guid, EditCredentialEntity> dictionary)
    {
        foreach (var edit in edits)
        {
            dictionary.AddRange(edit.ToEditCredentialEntities());
        }
    }

    private async ValueTask CreateAsync(
        DbCommand command,
        Credential[] creates,
        CancellationToken ct
    )
    {
        if (creates.Length == 0)
        {
            return;
        }

        var entities = new CredentialEntity[creates.Length];

        for (var index = 0; index < creates.Length; index++)
        {
            var credential = creates[index];
            var entity = credential.ToCredentialEntity();
            entity.OrderIndex = uint.MaxValue;
            entities[index] = entity;
        }

        if (entities.Length != 0)
        {
            await command.ExecuteNonQueryAsync(entities.CreateInsertQuery(), ct);
        }
    }

    private async ValueTask UpdateChangeOrderAsync(
        DbCommand command,
        ChangeOrder[] changeOrders,
        List<ValidationError> errors,
        AutoDictionary<Guid, EditCredentialEntity> edits,
        CancellationToken ct
    )
    {
        if (changeOrders.Length == 0)
        {
            return;
        }

        var allInsertIds = changeOrders.SelectMany(x => x.InsertIds).Distinct().ToArray();

        var insertItems = await command
            .ReadCredentialsAsync(allInsertIds.CreateSelectCredentialsQuery(), ct)
            .ToArrayAsync();

        var insertItemsDictionary = insertItems.ToDictionary(x => x.Id).ToFrozenDictionary();
        var startIds = changeOrders.Select(x => x.StartId).Distinct().ToArray();

        var startItems = await command
            .ReadCredentialsAsync(startIds.CreateSelectCredentialsQuery(), ct)
            .ToArrayAsync();

        var startItemsDictionary = startItems.ToDictionary(x => x.Id).ToFrozenDictionary();

        var parentItems = startItems
            .Select(x => x.ParentId)
            .WhereNotNullStruct()
            .Distinct()
            .ToArray();

        var allSiblings = await command
            .ReadCredentialsAsync(
                new(
                    $"{CredentialsExt.SelectQuery} WHERE IN ({parentItems.ToParameterNames("ParentId")})",
                    parentItems.ToQueryParameters("ParentId")
                ),
                ct
            )
            .ToArrayAsync();

        if (startItems.Any(x => x.ParentId is null))
        {
            allSiblings = await command
                .ReadCredentialsAsync($"{CredentialsExt.SelectQuery} WHERE ParentId IS NULL;", ct)
                .ToArrayAsync();
        }

        foreach (var changeOrder in changeOrders)
        {
            var inserts = changeOrder
                .InsertIds.Select(x => insertItemsDictionary[x])
                .OrderBy(x => x.OrderIndex)
                .ToFrozenSet();

            if (!startItemsDictionary.TryGetValue(changeOrder.StartId, out var item))
            {
                errors.Add(new NotFoundValidationError(changeOrder.StartId.ToString()));

                continue;
            }

            var order = changeOrder;
            var siblings = allSiblings
                .Where(x => x.ParentId == item.ParentId && !order.InsertIds.Contains(x.Id))
                .OrderBy(x => x.OrderIndex)
                .ToList();

            var startItem = siblings.First(x => x.Id == changeOrder.StartId);
            var startIndex = siblings.IndexOf(startItem);
            siblings.InsertRange(changeOrder.IsAfter ? startIndex + 1 : startIndex, inserts);

            for (var i = 0; i < siblings.Count; i++)
            {
                var isEditOrderIndex = siblings[i].OrderIndex != i + 1;
                var isEditParentId = siblings[i].ParentId != startItem.ParentId;

                if (!isEditOrderIndex && !isEditParentId)
                {
                    continue;
                }

                var edit = edits.GetItem(siblings[i].Id);
                edit.IsEditOrderIndex = isEditOrderIndex;
                edit.IsEditParentId = isEditParentId;
                edit.OrderIndex = (uint)i + 1;
                edit.ParentId = item.ParentId;
            }
        }
    }
}
