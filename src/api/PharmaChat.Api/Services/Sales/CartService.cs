using PharmaChat.Api.Persistence;
using PharmaChat.Api.Endpoints;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Domain.Orders;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PharmaChat.Infrastructure.Kb;
using PharmaChat.Infrastructure.Rag;
using System.Text.Json;
using System.Globalization;

namespace PharmaChat.Api.Services.Sales;

public sealed record CartCustomerPatch(string? RecipientName = null, string? Phone = null, string? Address = null);
public sealed record CartItemUpdate(string ProductCode, int Quantity, RagChunk Evidence);
public sealed record ValidatedProduct(ProductFact Fact, CartSourceResponse Source);

public sealed class CartService(AppDbContext db)
{
    private sealed record Source(Guid Module, string Code, Guid Version, Guid Generation, string Body, string Hash, string[] Chunks);
    private static readonly string[] Headers = ["product_code", "name", "unit", "price_vnd", "stock_quantity"];

    public async Task<ValidatedProduct> ValidateProductAsync(Guid tenant, string sku, RagChunk evidence, CancellationToken ct = default) =>
        Validate(sku, evidence, tenant, await SourcesAsync(tenant, ct));

    // Caller owns SaveChanges and commit, including the fenced job/message/outbox changes.
    public async Task<ConversationCart> UpdateAsync(Guid tenant, Guid conversation, long expectedRevision, CartCustomerPatch customer,
        IReadOnlyList<CartItemUpdate> updates, CancellationToken ct = default, bool checkout = false, IReadOnlyList<RagChunk>? checkoutEvidence = null)
    {
        RequireTransaction(tenant);
        if (await db.Conversations.FromSqlInterpolated($"SELECT * FROM conversations WITH(UPDLOCK,HOLDLOCK) WHERE tenant_id={tenant} AND id={conversation}")
            .SingleOrDefaultAsync(ct) is null) throw new ArgumentException("conversation_unavailable");
        var cart = await db.ConversationCarts.FromSqlInterpolated($"SELECT * FROM conversation_carts WITH(UPDLOCK,HOLDLOCK) WHERE tenant_id={tenant} AND conversation_id={conversation}")
            .Include(c => c.Items).SingleOrDefaultAsync(ct);
        if ((cart?.Revision ?? 0) != expectedRevision) throw new ArgumentException("cart_revision_conflict");
        var name = Patch(customer.RecipientName, cart?.RecipientName, 256);
        var phone = Patch(customer.Phone, cart?.Phone, 32);
        var address = Patch(customer.Address, cart?.Address, 1024);
        if (phone is not null && (phone.TrimStart('+').Length is < 8 or > 15 || phone.TrimStart('+').Any(c => c is < '0' or > '9') || phone.Count(c => c == '+') > 1 || phone.Contains('+') && !phone.StartsWith('+')))
            throw new ArgumentException("invalid_customer_phone");
        if (updates.Any(u => string.IsNullOrWhiteSpace(u.ProductCode)) ||
            updates.Select(u => u.ProductCode.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != updates.Count)
            throw new ArgumentException("duplicate_product_update");
        var sources = updates.Count > 0 || cart?.Items.Count > 0 ? await SourcesAsync(tenant, ct) : [];
        var proposed = new List<(ValidatedProduct Product, int Quantity)>();
        foreach (var item in cart?.Items ?? [])
        {
            if (updates.Any(u => string.Equals(u.ProductCode.Trim(), item.ProductCode, StringComparison.OrdinalIgnoreCase))) continue;
            if (checkout)
            {
                proposed.Add((CurrentProduct(item.ProductCode, tenant, sources), item.Quantity));
                continue;
            }
            var source = sources.SingleOrDefault(s => s.Version == item.VersionId && s.Generation == item.GenerationId);
            if (source is null || item.ChunkIndex >= source.Chunks.Length || EmbeddingIdentity.Hash(source.Chunks[item.ChunkIndex]) != item.ChunkHash || source.Hash != item.ContentHash)
                throw new ArgumentException("source_changed");
            proposed.Add((Validate(item.ProductCode, new(item.VersionId.ToString(), item.ModuleCode, source.Chunks[item.ChunkIndex], 1,
                tenant, item.GenerationId, item.ChunkIndex), tenant, sources), item.Quantity));
        }
        foreach (var update in updates.OrderBy(u => u.ProductCode, StringComparer.OrdinalIgnoreCase))
            proposed.Add((Validate(update.ProductCode, update.Evidence, tenant, sources), update.Quantity));
        long subtotal = 0;
        foreach (var (product, quantity) in proposed) subtotal = checked(subtotal + ProductFactValidator.Subtotal(product.Fact, quantity));
        FeePolicy? fees = null; long? total = null;
        if (checkout)
        {
            if (name is null || phone is null || address is null) throw new ArgumentException("needs_customer_info");
            if (proposed.Count == 0) throw new ArgumentException("product_missing_or_duplicate");
            var policies = sources.SelectMany(s => FeePolicyValidator.LocatedRows(s.Body).Select(p => {
                var offset = 0; var index = 0;
                while (index < s.Chunks.Length && offset + ContentLength(s.Chunks[index]) <= p.Start) offset += ContentLength(s.Chunks[index++]);
                if (index >= s.Chunks.Length || offset >= p.Start + p.Length) throw new ArgumentException("invalid_fee_policy");
                return (Policy: new FeePolicy(p.Fact, new(s.Module, s.Code, s.Version, s.Generation, index, s.Hash,
                    EmbeddingIdentity.Hash(s.Chunks[index]), EmbeddingIdentity.Hash(p.Raw.Trim()))), Source: s, p.Start, p.Length);
            })).ToArray();
            if (policies.Length != 1) throw new ArgumentException("fee_policy_unavailable");
            var selected = policies[0]; fees = selected.Policy;
            var known = cart?.FeePolicyJson is null ? null : JsonSerializer.Deserialize<FeePolicy>(cart.FeePolicyJson);
            if (known is null || known.Policy != fees.Policy || known.Source.ModuleId != fees.Source.ModuleId)
            {
                var evidence = checkoutEvidence?.FirstOrDefault(e => CoversRow(e, tenant, selected.Source, selected.Start, selected.Length));
                if (evidence is null) throw new ArgumentException("fee_evidence_unavailable");
                fees = fees with { Source = fees.Source with { ChunkIndex = evidence.ChunkIndex!.Value, ChunkHash = EmbeddingIdentity.Hash(evidence.Snippet) } };
            }
            total = checked(checked(subtotal + fees.Policy.FeeVnd) - fees.Policy.DiscountVnd);
            if (total <= 0) throw new ArgumentException("invalid_cart_total");
            if (proposed.Sum(p => p.Product.Fact.Name.Length + p.Product.Fact.ProductCode.Length + p.Product.Fact.Unit.Length + 100) > 19000)
                throw new ArgumentException("quote_too_large");
        }
        var id = cart?.Id ?? Guid.NewGuid();
        var items = proposed.OrderBy(p => p.Product.Fact.ProductCode, StringComparer.OrdinalIgnoreCase).Select(p => Item(tenant, id, p.Product, p.Quantity)).ToList();
        if (cart is not null && cart.RecipientName == name && cart.Phone == phone && cart.Address == address &&
            JsonSerializer.Serialize(cart.Items.OrderBy(i => i.ProductCode, StringComparer.OrdinalIgnoreCase).Select(ToResponse)) == JsonSerializer.Serialize(items.Select(ToResponse)) &&
            (!checkout || cart.FeePolicyJson == JsonSerializer.Serialize(fees))) return cart;
        var revision = checked((cart?.Revision ?? 0) + 1);
        if (cart is null)
        {
            cart = new() { Id = id, TenantId = tenant, ConversationId = conversation };
            db.ConversationCarts.Add(cart);
        }
        foreach (var item in items)
        {
            var existing = cart.Items.SingleOrDefault(i => i.NormalizedCode == item.NormalizedCode);
            if (existing is null)
            {
                cart.Items.Add(item);
                // Client-generated IDs must be inserted when added to an existing tracked cart.
                db.ConversationCartItems.Add(item);
            }
            else { item.Id = existing.Id; db.Entry(existing).CurrentValues.SetValues(item); }
        }
        cart.RecipientName = name; cart.Phone = phone; cart.Address = address;
        cart.Revision = revision; cart.UpdatedAt = DateTimeOffset.UtcNow;
        cart.CheckState = Missing(cart).Count > 0 ? "needs_customer_info" : "needs_fee_policy";
        cart.CheckReason = null;
        cart.FeeVnd = fees?.Policy.FeeVnd; cart.DiscountVnd = fees?.Policy.DiscountVnd; cart.QuotedTotalVnd = total;
        cart.FeePolicyJson = fees is null ? null : JsonSerializer.Serialize(fees);
        cart.QuoteFingerprint = null; cart.QuoteCartRevision = null; cart.QuoteModeRevision = null;
        cart.QuoteMessageId = null; cart.QuoteSentInboundFloor = null;
        return cart;
    }

    public async Task<CartResponse?> GetAsync(Guid conversation, CancellationToken ct = default)
    {
        if (!await db.Conversations.AnyAsync(c => c.Id == conversation, ct)) return null;
        var cart = await db.ConversationCarts.AsNoTracking().Include(c => c.Items).SingleOrDefaultAsync(c => c.ConversationId == conversation, ct);
        if (cart is null) return null;
        var items = cart.Items.OrderBy(i => i.ProductCode, StringComparer.OrdinalIgnoreCase).Select(ToResponse).ToArray();
        long subtotal = 0; foreach (var item in cart.Items) subtotal = checked(subtotal + checked(item.Quantity * item.PriceVnd));
        var policy = cart.FeePolicyJson is null ? null : JsonSerializer.Deserialize<FeePolicy>(cart.FeePolicyJson);
        return new(cart.Revision, new(cart.RecipientName, cart.Phone, cart.Address), items, Amount(subtotal), Missing(cart), cart.CheckState, cart.CheckReason,
            cart.FeeVnd.HasValue ? Amount(cart.FeeVnd.Value) : null, cart.DiscountVnd.HasValue ? Amount(cart.DiscountVnd.Value) : null,
            cart.QuotedTotalVnd.HasValue ? Amount(cart.QuotedTotalVnd.Value) : null, policy is null ? null : new(policy.Policy.PolicyCode, policy.Source),
            cart.QuoteFingerprint is null ? null : cart.QuoteRevision);
    }

    private static string? Patch(string? value, string? known, int max)
    {
        if (value is null) return known;
        value = value.Trim();
        if (value.Length == 0 || value.Length > max || value.Any(char.IsControl)) throw new ArgumentException("invalid_customer_field");
        return value;
    }

    private static List<string> Missing(ConversationCart cart)
    {
        var fields = new List<string>();
        if (cart.RecipientName is null) fields.Add("recipient_name");
        if (cart.Phone is null) fields.Add("phone");
        if (cart.Address is null) fields.Add("address");
        return fields;
    }

    private void RequireTransaction(Guid tenant)
    {
        if (tenant == Guid.Empty || tenant != db.ModelTenantId) throw new ArgumentException("tenant_unavailable");
        if (!db.Database.IsSqlServer() || db.Database.CurrentTransaction is null) throw new InvalidOperationException("Sales facts require the caller's SQL transaction.");
    }

    private async Task<List<Source>> SourcesAsync(Guid tenant, CancellationToken ct)
    {
        RequireTransaction(tenant);
        var connection = (SqlConnection)db.Database.GetDbConnection();
        var transaction = (SqlTransaction)db.Database.CurrentTransaction!.GetDbTransaction();
        await using var active = SqlEmbeddingGenerationStore.Command(connection, transaction,
            "SELECT generation_id FROM embedding_active WITH(HOLDLOCK) WHERE tenant_id=@tenant", ("@tenant", tenant));
        var generation = await active.ExecuteScalarAsync(ct);
        if (generation is not Guid generationId) throw new ArgumentException("evidence_unavailable");
        await using var command = SqlEmbeddingGenerationStore.Command(connection, transaction, """
            SELECT m.id,m.code,v.id,v.content_md,v.content_checksum,em.content_hash,em.chunk_hashes,em.module_code
            FROM kb_versions v WITH(HOLDLOCK)
            JOIN kb_modules m WITH(HOLDLOCK) ON m.id=v.kb_module_id AND m.active_version_id=v.id
            LEFT JOIN embedding_manifests em WITH(HOLDLOCK) ON em.tenant_id=m.tenant_id AND em.generation_id=@generation AND em.kb_version_id=v.id
            WHERE m.tenant_id=@tenant AND m.status='active' AND m.deleted_at IS NULL
              AND v.status='deployed' AND v.deleted_at IS NULL
            ORDER BY v.id
            """, ("@tenant", tenant), ("@generation", generationId));
        var sources = new List<Source>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var body = reader.GetString(3); var hash = EmbeddingIdentity.Hash(body);
            var chunks = KbDeployService.ChunkContent(body).ToArray();
            if (reader.IsDBNull(5) || reader.IsDBNull(6) || reader.IsDBNull(7) || reader.GetString(4) != hash || reader.GetString(5) != hash || reader.GetString(7) != reader.GetString(1))
                throw new ArgumentException("evidence_unavailable");
            string[]? hashes;
            try { hashes = JsonSerializer.Deserialize<string[]>(reader.GetString(6)); }
            catch (JsonException) { throw new ArgumentException("evidence_unavailable"); }
            if (hashes is null || !hashes.SequenceEqual(chunks.Select(EmbeddingIdentity.Hash))) throw new ArgumentException("evidence_unavailable");
            sources.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetGuid(2), generationId, body, hash, chunks));
        }
        return sources;
    }

    private static ValidatedProduct Validate(string sku, RagChunk evidence, Guid tenant, List<Source> sources)
    {
        if (string.IsNullOrWhiteSpace(sku) || evidence.TenantId != tenant || evidence.GenerationId is null || evidence.ChunkIndex is null || !Guid.TryParse(evidence.KbVersionId, out var version))
            throw new ArgumentException("invalid_evidence");
        var source = sources.SingleOrDefault(s => s.Version == version && s.Generation == evidence.GenerationId && s.Code == evidence.ModuleCode);
        if (source is null || evidence.ChunkIndex < 0 || evidence.ChunkIndex >= source.Chunks.Length || source.Chunks[evidence.ChunkIndex.Value] != evidence.Snippet)
            throw new ArgumentException("invalid_evidence");
        var rows = sources.SelectMany(s => Rows(s).Select(row => (Source: s, row.Fact, row.Raw, row.Start, row.Length))).ToList();
        var matches = rows.Where(r => string.Equals(r.Fact.ProductCode, sku.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count != 1) throw new ArgumentException("product_missing_or_duplicate");
        var selected = matches[0];
        // ChunkContent changes only whitespace; offsets in the remaining text bind even a split row to its actual chunk.
        var chunkStart = source.Chunks.Take(evidence.ChunkIndex.Value).Sum(ContentLength);
        var chunkEnd = chunkStart + ContentLength(evidence.Snippet);
        if (selected.Source.Version != source.Version || chunkStart >= selected.Start + selected.Length || chunkEnd <= selected.Start)
            throw new ArgumentException("row_not_in_evidence");
        return new(selected.Fact, new(source.Module, source.Code, source.Version, source.Generation, evidence.ChunkIndex.Value, source.Hash,
            EmbeddingIdentity.Hash(evidence.Snippet), EmbeddingIdentity.Hash(selected.Raw.Trim())));
    }

    private static ValidatedProduct CurrentProduct(string sku, Guid tenant, List<Source> sources)
    {
        var matches = sources.SelectMany(s => Rows(s).Where(r => string.Equals(r.Fact.ProductCode, sku, StringComparison.OrdinalIgnoreCase)).Select(r => (s, r))).ToArray();
        if (matches.Length != 1) throw new ArgumentException("product_missing_or_duplicate");
        var (source, row) = matches[0]; var offset = 0;
        for (var index = 0; index < source.Chunks.Length; index++)
        {
            var end = offset + ContentLength(source.Chunks[index]);
            if (offset < row.Start + row.Length && end > row.Start)
                return Validate(sku, new(source.Version.ToString(), source.Code, source.Chunks[index], 1, tenant, source.Generation, index), tenant, sources);
            offset = end;
        }
        throw new ArgumentException("invalid_evidence");
    }

    private static int ContentLength(string text) => text.Count(c => !char.IsWhiteSpace(c));

    private static bool CoversRow(RagChunk evidence, Guid tenant, Source source, int rowStart, int rowLength)
    {
        if (evidence.TenantId != tenant || evidence.GenerationId != source.Generation ||
            !Guid.TryParse(evidence.KbVersionId, out var version) || version != source.Version || evidence.ModuleCode != source.Code ||
            evidence.ChunkIndex is not { } index || index < 0 || index >= source.Chunks.Length || evidence.Snippet != source.Chunks[index]) return false;
        var start = source.Chunks.Take(index).Sum(ContentLength);
        return start < rowStart + rowLength && start + ContentLength(evidence.Snippet) > rowStart;
    }

    private static IEnumerable<(ProductFact Fact, string Raw, int Start, int Length)> Rows(Source source)
    {
        int[]? columns = null;
        var offset = 0;
        foreach (var line in source.Body.Split('\n'))
        {
            var start = offset;
            var length = ContentLength(line);
            offset += length;
            if (!line.Contains('|') || string.IsNullOrWhiteSpace(line)) { columns = null; continue; }
            var cells = ProductFactValidator.Cells(line);
            if (cells.Any(c => c.Equals("product_code", StringComparison.OrdinalIgnoreCase)))
            {
                if (cells.Length != Headers.Length || cells.Distinct(StringComparer.OrdinalIgnoreCase).Count() != Headers.Length ||
                    Headers.Any(h => !cells.Contains(h, StringComparer.OrdinalIgnoreCase))) throw new ArgumentException("invalid_product_header");
                columns = Headers.Select(h => Array.FindIndex(cells, c => c.Equals(h, StringComparison.OrdinalIgnoreCase))).ToArray();
                continue;
            }
            if (columns is null) continue;
            if (cells.Length == 5 && cells.All(c => c.Trim(':').Length >= 3 && c.Trim(':').All(ch => ch == '-'))) continue;
            if (cells.Length != 5) throw new ArgumentException("invalid_product_row");
            yield return (ProductFactValidator.ParseRow(string.Join('|', columns.Select(index => cells[index]))), line.TrimEnd('\r'), start, length);
        }
    }

    private static ConversationCartItem Item(Guid tenant, Guid cart, ValidatedProduct product, int quantity) => new()
    {
        TenantId = tenant, CartId = cart, ProductCode = product.Fact.ProductCode, NormalizedCode = product.Fact.ProductCode.ToUpperInvariant(),
        Name = product.Fact.Name, Unit = product.Fact.Unit, PriceVnd = product.Fact.PriceVnd, StockQuantity = product.Fact.StockQuantity, Quantity = quantity,
        ModuleId = product.Source.ModuleId, ModuleCode = product.Source.ModuleCode, VersionId = product.Source.VersionId,
        GenerationId = product.Source.GenerationId, ChunkIndex = product.Source.ChunkIndex, ContentHash = product.Source.ContentHash,
        ChunkHash = product.Source.ChunkHash, RowHash = product.Source.RowHash
    };

    private static CartItemResponse ToResponse(ConversationCartItem item) => new(item.ProductCode, item.Name, item.Unit, item.Quantity,
        Amount(item.PriceVnd), Amount(checked(item.Quantity * item.PriceVnd)), new(item.ModuleId, item.ModuleCode, item.VersionId,
            item.GenerationId, item.ChunkIndex, item.ContentHash, item.ChunkHash, item.RowHash));

    private static string Amount(long value) => value.ToString(CultureInfo.InvariantCulture);
}
