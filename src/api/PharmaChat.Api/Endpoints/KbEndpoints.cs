using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PharmaChat.Api.Services;
using PharmaChat.Infrastructure.Documents;
using Microsoft.AspNetCore.Http.Features;

namespace PharmaChat.Api.Endpoints;

public static class KbEndpoints
{
    public static IEndpointRouteBuilder MapKb(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/kb").WithTags("Knowledge Base").RequireAuthorization();

        // Modules
        group.MapGet("/modules", GetModulesAsync);
        group.MapGet("/modules/{id:guid}", GetModuleDetailAsync);
        group.MapPost("/modules", CreateModuleAsync).RequireAuthorization("staff");
        group.MapPut("/modules/{id:guid}", UpdateModuleAsync).RequireAuthorization("staff");
        group.MapDelete("/modules/{id:guid}", DeleteModuleAsync).RequireAuthorization("staff");

        // Versions
        group.MapGet("/modules/{moduleId:guid}/versions", GetVersionsAsync);
        group.MapGet("/modules/{moduleId:guid}/compare", CompareAsync);
        group.MapPost("/modules/{moduleId:guid}/versions", CreateVersionAsync).RequireAuthorization("staff");
        group.MapPost("/modules/{moduleId:guid}/documents", UploadDocumentAsync).RequireAuthorization("staff")
            .WithMetadata(new RequestSizeLimitAttribute(DocumentStorage.MaxFileBytes + 65536));
        group.MapGet("/modules/{moduleId:guid}/documents", ListDocumentsAsync);
        group.MapGet("/modules/{moduleId:guid}/documents/{documentId:guid}/download", DownloadDocumentAsync);
        group.MapGet("/versions/{id:guid}", GetVersionAsync);
        group.MapPut("/versions/{id:guid}", UpdateVersionAsync).RequireAuthorization("staff");
        group.MapPost("/versions/{id:guid}/upload", UploadFileAsync).RequireAuthorization("staff")
            .WithMetadata(new RequestSizeLimitAttribute(DocumentStorage.MaxFileBytes + 65536));
        group.MapPost("/versions/{id:guid}/deploy", DeployVersionAsync).RequireAuthorization("staff");
        group.MapPost("/versions/{id:guid}/restore", RestoreVersionAsync).RequireAuthorization("staff");
        group.MapPost("/versions/{id:guid}/rollback", RestoreVersionAsync).RequireAuthorization("staff");

        return app;
    }

    private static async Task<IResult> GetModulesAsync(KbService kbService)
    {
        var modules = await kbService.GetModulesAsync();
        return Results.Ok(modules);
    }

    private static async Task<IResult> GetModuleDetailAsync(Guid id, KbService kbService)
    {
        var result = await kbService.GetModuleDetailAsync(id);
        if (result is null)
            return Results.NotFound(new KbErrorResponse("Khong tim thay module"));
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateModuleAsync(
        [FromBody] CreateModuleRequest request, KbService kbService, ClaimsPrincipal user)
    {
        var result = await kbService.CreateModuleAsync(request, Actor(user));
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!,
                result.Error == "Ma module da ton tai" ? "module_code_exists" : null,
                result.Error == "Ma module da ton tai" ? "code" : null));
        return Results.Created($"/api/kb/modules/{result.Value!.Id}", result.Value);
    }

    private static async Task<IResult> UpdateModuleAsync(
        Guid id, [FromBody] UpdateModuleRequest request, KbService kbService)
    {
        var result = await kbService.UpdateModuleAsync(id, request);
        if (result.IsError)
            return ModuleError(result.Error!);
        return Results.Ok(result.Value);
    }

    private static async Task<IResult> DeleteModuleAsync(Guid id, KbService kbService)
    {
        var result = await kbService.DeleteModuleAsync(id);
        if (result.IsError)
            return ModuleError(result.Error!);
        return Results.NoContent();
    }

    private static async Task<IResult> GetVersionsAsync(Guid moduleId, KbService kbService)
    {
        var detail = await kbService.GetModuleDetailAsync(moduleId);
        if (detail is null)
            return Results.NotFound(new KbErrorResponse("Khong tim thay module"));
        return Results.Ok(detail.Versions);
    }

    private static async Task<IResult> CompareAsync(Guid moduleId, Guid from, Guid to, KbService kbService, CancellationToken ct)
    {
        var result = await kbService.CompareAsync(moduleId, from, to, ct);
        return result is null ? Results.NotFound(new KbErrorResponse("Khong tim thay version")) : Results.Ok(result);
    }

    private static async Task<IResult> CreateVersionAsync(Guid moduleId, KbService kbService, ClaimsPrincipal user, [FromBody] CreateDraftRequest? request = null)
    {
        var result = await kbService.CreateVersionAsync(moduleId, Actor(user), request);
        if (result.IsError)
            return ModuleError(result.Error!);
        return Results.Created($"/api/kb/versions/{result.Value!.Id}", result.Value);
    }

    private static async Task<IResult> GetVersionAsync(Guid id, KbService kbService)
    {
        var result = await kbService.GetVersionAsync(id);
        if (result.IsError)
            return Results.NotFound(new KbErrorResponse(result.Error!));
        return Results.Ok(result.Value);
    }

    private static async Task<IResult> UpdateVersionAsync(
        Guid id, [FromBody] CreateVersionRequest request, KbService kbService, ClaimsPrincipal user)
    {
        var result = await kbService.UpdateVersionContentAsync(id, request.ContentMd, request.ExpectedChecksum, Actor(user));
        if (result.IsError)
            return ModuleError(result.Error!);
        return Results.Ok(result.Value);
    }

    private static Guid? Actor(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) ? actor : null;

    private static IResult ModuleError(string error) => Results.Json(new KbErrorResponse(error), statusCode:
        error is "Khong tim thay module" or "Khong tim thay version" ? 404
            : error is "module_archived" or "draft_conflict" or "version_locked" or "publish_conflict" ? 409 : 400);

    private static async Task<IResult> UploadFileAsync(Guid id, HttpRequest request, KbDocumentService documents,
        ClaimsPrincipal user, CancellationToken ct)
    {
        var moduleId = await documents.LegacyModuleAsync(id, ct);
        return moduleId is null ? Results.NotFound() : await ReceiveDocumentAsync(moduleId.Value, request, documents, user, ct, true);
    }

    private static Task<IResult> UploadDocumentAsync(Guid moduleId, HttpRequest request, KbDocumentService documents,
        ClaimsPrincipal user, CancellationToken ct) => ReceiveDocumentAsync(moduleId, request, documents, user, ct);

    private static async Task<IResult> ReceiveDocumentAsync(Guid moduleId, HttpRequest request, KbDocumentService documents,
        ClaimsPrincipal user, CancellationToken ct, bool legacy = false)
    {
        if (!await documents.OwnsModuleAsync(moduleId, ct)) return Results.NotFound();
        try
        {
            var bodyLimit = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodyLimit is { IsReadOnly: false }) bodyLimit.MaxRequestBodySize = DocumentStorage.MaxFileBytes + 65536;
            if (!request.HasFormContentType) throw new DocumentValidationException("document_unsupported_type");
            if (request.ContentLength > DocumentStorage.MaxFileBytes + 65536)
                throw new DocumentValidationException("document_too_large");
            var form = await request.ReadFormAsync(new FormOptions
            {
                MultipartBodyLengthLimit = DocumentStorage.MaxFileBytes + 65536,
                ValueLengthLimit = 128, ValueCountLimit = 4, MultipartHeadersLengthLimit = 4096
            }, ct);
            if (form.Files.Count != 1 || form.Files[0].Name != "file")
                throw new DocumentValidationException("document_missing");
            var values = form["requestId"];
            var requestId = legacy && values.Count == 0 ? Guid.NewGuid() :
                values.Count == 1 && Guid.TryParse(values[0], out var parsed) && parsed != Guid.Empty ? parsed : Guid.Empty;
            if (requestId == Guid.Empty) throw new DocumentValidationException("document_conflict");
            Guid? actor = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ? actorId : null;
            var accepted = await documents.UploadAsync(moduleId, requestId, form.Files[0], actor, ct);
            return Results.Accepted($"/api/jobs/{accepted.JobId}", accepted);
        }
        catch (KeyNotFoundException) { return Results.NotFound(); }
        catch (DocumentValidationException ex) { return DocumentError(ex.Code); }
        catch (InvalidDataException) { return DocumentError("document_too_large"); }
        catch (BadHttpRequestException ex) when (ex.StatusCode == 413) { return DocumentError("document_too_large"); }
        catch (IOException) { return DocumentError("document_storage_unavailable", 503); }
        catch (UnauthorizedAccessException) { return DocumentError("document_storage_unavailable", 503); }
    }

    private static async Task<IResult> ListDocumentsAsync(Guid moduleId, KbDocumentService documents, CancellationToken ct)
    {
        var metadata = await documents.ListAsync(moduleId, ct);
        return metadata is null ? Results.NotFound() : Results.Ok(metadata);
    }

    private static async Task<IResult> DownloadDocumentAsync(Guid moduleId, Guid documentId, KbDocumentService documents, CancellationToken ct)
    {
        var document = await documents.FindAsync(moduleId, documentId, ct);
        if (document is null) return Results.NotFound();
        try { return Results.File(documents.OpenRead(document), "application/octet-stream", document.OriginalName); }
        catch (FileNotFoundException) { return DocumentError("document_missing", 404); }
        catch (DocumentValidationException ex) { return DocumentError(ex.Code); }
        catch (IOException) { return DocumentError("document_storage_unavailable", 503); }
        catch (UnauthorizedAccessException) { return DocumentError("document_storage_unavailable", 503); }
    }

    private static IResult DocumentError(string code, int? status = null) => Results.Json(new
    {
        error = code switch
        {
            "document_too_large" => "Tệp vượt quá giới hạn 10 MiB.",
            "document_empty" => "Tệp không có nội dung.",
            "document_conflict" => "Yêu cầu tải lên không hợp lệ hoặc đã được dùng cho tệp khác.",
            "document_unsupported_type" => "Chỉ hỗ trợ một tệp TXT, MD, DOCX, XLSX, CSV hoặc PDF.",
            "document_invalid_mime" => "Loại nội dung của tệp không hợp lệ.",
            "document_invalid_name" => "Tên tệp không hợp lệ.",
            "document_protected" => "Tệp được mã hóa bằng mật khẩu. Hãy tải bản không mã hóa.",
            "document_invalid_package" => "Tệp Office bị hỏng hoặc không khớp định dạng.",
            "document_resource_limit" => "Tệp vượt giới hạn xử lý hoặc dùng cấu trúc nén chưa được hỗ trợ an toàn. Hãy xuất lại tệp đơn giản hơn.",
            "document_csv_invalid" => "Tệp CSV có dấu nháy hoặc số cột không nhất quán. Hãy kiểm tra và xuất lại tệp.",
            "document_csv_ambiguous" => "Không xác định được dấu phân cách CSV. Hãy dùng nhất quán dấu phẩy, chấm phẩy hoặc tab và đặt nội dung chứa dấu phân cách trong dấu nháy kép.",
            "document_pdf_invalid" => "Tệp PDF bị hỏng hoặc không thể đọc đầy đủ. Hãy xuất lại tệp.",
            "document_pdf_no_text" => "Tệp PDF chưa có văn bản có thể trích xuất",
            "document_formula_uncached" => "Tệp XLSX có công thức chưa có kết quả lưu. Hãy tính toán và lưu lại trong Excel trước khi tải lên.",
            "document_storage_unavailable" => "Chưa thể truy cập kho tài liệu. Hãy thử lại.",
            _ => "Không thể đọc tài liệu. Hãy kiểm tra tệp và thử lại."
        }, code
    }, statusCode: status ?? (code == "document_conflict" ? 409 : code == "document_too_large" ? 413 : 400));

    private static async Task<IResult> DeployVersionAsync(Guid id, [FromBody] PublishVersionRequest request,
        KbService kbService, ClaimsPrincipal user, CancellationToken ct)
    {
        Guid? actor=Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier),out var actorId)?actorId:null;
        var result=await kbService.DeployVersionAsync(id,request,actor,ct);
        if(result.IsError) return Results.Json(new { error=result.Error,code=result.Error },statusCode:result.Error=="publish_conflict"?409:result.Error=="publish_profile_unavailable"?503:400);
        return Results.Accepted($"/api/jobs/{result.Value!.JobId}",result.Value);
    }

    private static async Task<IResult> RestoreVersionAsync(Guid id, [FromBody] PublishVersionRequest request,
        KbService kbService, ClaimsPrincipal user, CancellationToken ct)
    {
        Guid? actor=Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier),out var actorId)?actorId:null;
        var result=await kbService.RestoreVersionAsync(id,request,actor,ct);
        if(result.IsError) return Results.Json(new { error=result.Error,code=result.Error },statusCode:result.Error=="publish_conflict"?409:result.Error=="publish_profile_unavailable"?503:400);
        return Results.Accepted($"/api/jobs/{result.Value!.JobId}",result.Value);
    }
}
