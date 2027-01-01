using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Services.Persistence;

/// <summary>An unused one-time registration invite stored in MongoDB.</summary>
/// <param name="Id">Short operator-visible identifier for listing and revoking.</param>
/// <param name="Hash">SHA-256 hex digest of the invite code.</param>
/// <param name="CreatedAt">Unix seconds when the invite was created.</param>
internal sealed record InviteRecord(string Id, string Hash, long CreatedAt);

/// <summary>
/// Invite collection: <c>invites</c> (one document per unused one-time registration code: <c>_id</c>,
/// <c>hash</c> with a unique index, and <c>createdAt</c>).
/// </summary>
public sealed partial class HostDatabase
{
    private IMongoCollection<BsonDocument> Invites => _accounts.Database.GetCollection<BsonDocument>("invites");

    /// <summary>Stores a new unused invite.</summary>
    internal bool InsertInvite(InviteRecord invite)
    {
        BsonDocument document = new()
        {
            ["_id"] = invite.Id,
            ["hash"] = invite.Hash,
            ["createdAt"] = invite.CreatedAt,
        };
        return Execute(() =>
        {
            try
            {
                Invites.InsertOne(document);
                return true;
            }
            catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
        });
    }

    /// <summary>Atomically removes and returns the unused invite with <paramref name="hash"/>, or null if absent.</summary>
    internal InviteRecord? ConsumeInviteByHash(string hash)
    {
        BsonDocument? deleted = Execute(() => Invites.FindOneAndDelete(new BsonDocument("hash", hash)));
        return deleted is null ? null : DecodeInvite(deleted);
    }

    /// <summary>
    /// Atomically consumes the unused invite matching <paramref name="inviteHash"/> and inserts <paramref name="account"/>
    /// in one transaction so a database failure or name collision never loses the invite.
    /// </summary>
    internal Accounts.AccountCreateResult InsertAccountWithInvite(long userId, Accounts.AccountRecord account, string inviteHash, bool firstStart = false)
    {
        BsonDocument document = NewAccountDocument(userId, account, firstStart);
        return Execute(() =>
        {
            using IClientSessionHandle session = _client.StartSession();
            return session.WithTransaction((transaction, cancellationToken) =>
            {
                BsonDocument? invite = Invites.Find(transaction, new BsonDocument("hash", inviteHash))
                    .FirstOrDefault(cancellationToken);
                if (invite is null)
                {
                    return Accounts.AccountCreateResult.InvalidInvite;
                }

                if (_accounts.Find(transaction, new BsonDocument("nameKey", account.NameKey)).FirstOrDefault(cancellationToken) is not null)
                {
                    return Accounts.AccountCreateResult.NameTaken;
                }

                try
                {
                    _accounts.InsertOne(transaction, document, cancellationToken: cancellationToken);
                }
                catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
                {
                    transaction.AbortTransaction(cancellationToken);
                    return Accounts.AccountCreateResult.NameTaken;
                }

                Invites.DeleteOne(transaction, new BsonDocument("_id", invite["_id"]), cancellationToken: cancellationToken);
                return Accounts.AccountCreateResult.Created;
            });
        });
    }

    /// <summary>Every unused invite, oldest first.</summary>
    internal IReadOnlyList<InviteRecord> ListInvites()
    {
        List<BsonDocument> records = Execute(() => Invites.Find(FilterDefinition<BsonDocument>.Empty)
            .Sort(new BsonDocument { ["createdAt"] = 1, ["_id"] = 1 }).ToList());
        return [.. records.Select(DecodeInvite)];
    }

    /// <summary>Deletes the unused invite with <paramref name="id"/>.</summary>
    internal bool DeleteInvite(string id)
    {
        return Execute(() => Invites.DeleteOne(new BsonDocument("_id", id))).DeletedCount == 1;
    }

    private void InitializeInvites()
    {
        Execute(() => Invites.Indexes.CreateOne(new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("hash"), new CreateIndexOptions { Unique = true })));
    }

    private static InviteRecord DecodeInvite(BsonDocument record)
    {
        if (!record.TryGetValue("_id", out BsonValue? id) || !id.IsString
            || !record.TryGetValue("hash", out BsonValue? hash) || !hash.IsString
            || !record.TryGetValue("createdAt", out BsonValue? createdAt) || !createdAt.IsInt64)
        {
            throw new InvalidDataException("Invalid invite document");
        }

        return new InviteRecord(id.AsString, hash.AsString, createdAt.AsInt64);
    }
}
