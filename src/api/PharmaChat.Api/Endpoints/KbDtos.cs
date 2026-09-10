namespace PharmaChat.Api.Endpoints;

public record CreateModuleRequest(string Code, string Name, string? Description, string? OwnerRole);
public record UpdateModuleRequest(string Name, string? Description);
public record CreateVersionRequest(string ContentMd);
public record UploadFileRequest(IFormFile File);

public record ModuleResponse(Guid Id, string Code, string Name, string? Description, string Status, int VersionCount, DateTimeOffset CreatedAt);
public record ModuleDetailResponse(Guid Id, string Code, string Name, string? Description, string Status, List<VersionResponse> Versions);
public record VersionResponse(Guid Id, int Version, string Status, decimal? AccuracyScore, DateTimeOffset CreatedAt, DateTimeOffset? DeployedAt);
public record VersionDetailResponse(Guid Id, int Version, string ContentMd, string Status, decimal? AccuracyScore, DateTimeOffset CreatedAt);
public record KbErrorResponse(string Error);
