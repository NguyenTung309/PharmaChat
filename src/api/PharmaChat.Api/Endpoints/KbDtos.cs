namespace PharmaChat.Api.Endpoints;

public record CreateModuleRequest(string Code, string Name, string? Description, string? OwnerRole);
public record UpdateModuleRequest(string Name, string? Description);
public record CreateVersionRequest(string ContentMd, string? ExpectedChecksum = null);
public record CreateDraftRequest(Guid? SourceVersionId = null, string? ExpectedChecksum = null);
public record PublishVersionRequest(Guid RequestId, Guid? ExpectedActiveVersionId, string ExpectedChecksum);
public record PublishVersionResponse(Guid OperationId, Guid JobId, Guid VersionId);
public record UploadFileRequest(IFormFile File);

public record ModuleResponse(Guid Id, string Code, string Name, string? Description, string Status, int VersionCount, DateTimeOffset CreatedAt,
    Guid? ActiveVersionId = null, int? ActiveVersionNumber = null);
public record ModuleDetailResponse(Guid Id, string Code, string Name, string? Description, string Status, List<VersionResponse> Versions,
    Guid? ActiveVersionId, int VersionCount, DateTimeOffset CreatedAt);
public record VersionResponse(Guid Id, int Version, string Status, decimal? AccuracyScore, DateTimeOffset CreatedAt, DateTimeOffset? DeployedAt,
    string? IngestionStatus = null, string? IngestionErrorCode = null, Guid? PublishJobId = null, string? PublishState = null, bool CanRestore = false, Guid? CreatedBy = null);
public record VersionDetailResponse(Guid Id, int Version, string ContentMd, string Status, decimal? AccuracyScore, DateTimeOffset CreatedAt,
    string? IngestionStatus = null, string? IngestionErrorCode = null, string? Checksum = null, Guid? PublishJobId = null, string? PublishState = null, bool CanRestore = false,
    Guid? CreatedBy = null, DateTimeOffset? DeployedAt = null, bool CanEdit = false,
    DateTimeOffset? UpdatedAt = null, Guid? UpdatedBy = null, Guid? SourceVersionId = null,
    int? SourceVersionNumber = null, string? SourceChecksum = null, Guid? BaseVersionId = null);
public record KbErrorResponse(string Error, string? Code = null, string? Field = null);
public record KbCompareResponse(Guid ModuleId, KbCompareVersion From, KbCompareVersion To, bool HasChanges, IReadOnlyList<KbDiffLine> Lines);
public record KbCompareVersion(Guid Id, int Version, string ContentMd, string Checksum);
public record KbDiffLine(string Kind, string Text, int? FromLine, int? ToLine, int LineCount = 1);
