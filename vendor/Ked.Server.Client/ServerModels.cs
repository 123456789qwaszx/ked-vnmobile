using System.Text.Json.Serialization;

namespace Ked.Server.Client;

// 서버의 약속(docs/spec/openapi.yaml)에 적힌 꼴 그대로다. 모르는 칸은 무시한다.

/// <summary>거절 또는 실패의 까닭. <c>Code</c>가 약속이고 <c>Detail</c>은 사람이 읽는 글이다.</summary>
public sealed record ServerProblem(int Status, string Code, string Detail, string? ItemId = null)
{
    /// <summary><c>work_exists</c>일 때 이미 있는 작품.</summary>
    public string? WorkId { get; init; }

    /// <summary><c>revision_conflict</c>일 때 지금 머리의 번호.</summary>
    public int? Head { get; init; }

    /// <summary>서버에 닿지 못했다. 이 라이브러리가 붙이는 code다.</summary>
    public const string Network = "network";

    /// <summary>응답을 읽지 못했다. 이 라이브러리가 붙이는 code다.</summary>
    public const string BadResponse = "bad_response";

    /// <summary>받은 파일의 길이나 지문이 서버가 적어 준 것과 다르다. 서버도 같은 code를 쓴다.</summary>
    public const string PackageMismatch = "package_mismatch";
}

/// <summary>값 또는 까닭. 던지지 않고 결과로 답한다.</summary>
public sealed record ServerResult<T>(T? Value, ServerProblem? Problem) where T : class
{
    public bool Ok => Problem is null;
}

public sealed record ServerAccount(string AccountId, string DisplayName);

public sealed record ServerSession(string AccessToken, DateTimeOffset ExpiresAt, ServerAccount Account);

public sealed record InviteCheck(bool Usable);

/// <summary>
/// 시작한 외부 로그인. <c>AuthorizeUrl</c>을 브라우저로 열고, 브라우저가 앱으로 돌아오면 <c>LoginId</c> · 돌아온 코드 · <c>CodeVerifier</c>로 끝낸다.
/// <c>CodeVerifier</c>는 이 라이브러리가 지어낸 것이다 — 서버에 보내지 않고 앱이 쥐고 있다가 끝낼 때 낸다. 돌아오는 주소를 가로챈 쪽은 이것이 없다.
/// </summary>
public sealed record ServerLogin(string LoginId, string AuthorizeUrl, DateTimeOffset ExpiresAt)
{
    [JsonIgnore] public string CodeVerifier { get; init; } = "";
}

/// <summary>브라우저가 앱으로 돌아온 주소에서 읽은 것. <c>Code</c>나 <c>Error</c> 가운데 하나가 있다.</summary>
public sealed record LoginReturn(string LoginId, string? Code, string? Error);

/// <summary>표시 제목 · 창작자 · 이용 조건. 런처 Kl.Core의 <c>Listing</c>과 같은 칸이다.</summary>
public sealed record ServerListing(string Title, string Creator, string Terms);

/// <summary>꾸러미 파일(.kedpack) 전체의 길이와 SHA-256(소문자 16진수).</summary>
public sealed record ServerPackage(long Size, string Sha256);

public sealed record ServerVersion(int Number, string PackageId, ServerListing Listing, ServerPackage Package, DateTimeOffset CreatedAt);

/// <summary>등록물. 목록에서는 <c>Versions</c>가 없고 상세에서만 온다.</summary>
public sealed record ServerItem(string ItemId, string Target, string Kind, ServerAccount Owner, ServerVersion Latest,
    DateTimeOffset CreatedAt, IReadOnlyList<ServerVersion>? Versions = null);

public sealed record ServerItemPage(IReadOnlyList<ServerItem> Items, string? NextCursor = null);

/// <summary>
/// 받은 기록. <c>ked-sources/1</c>의 한 줄(<c>id</c> · <c>target</c> · <c>source</c>)은
/// <c>PackageId</c> · <c>Target</c> · <c>Listing</c>에서 그대로 나온다.
/// </summary>
public sealed record ServerAcquisition(string ItemId, int Version, string PackageId, string Target, string Kind,
    ServerListing Listing, ServerAccount Owner, ServerPackage Package, DateTimeOffset AcquiredAt);

public sealed record ServerAcquisitionList(IReadOnlyList<ServerAcquisition> Acquisitions);

public sealed record ServerUpload(string UploadId, long Size, string Sha256);

/// <summary>작품의 파일 하나 — 프로젝트 폴더에서 본 자리(<c>/</c>로 가른다)와 내용의 길이 · 지문.</summary>
public sealed record WorkFile(string Path, long Size, string Sha256);

/// <summary>작품의 어느 때의 모습. 요약에는 <c>Files</c>가 없고 시점 하나를 청할 때만 온다.</summary>
public sealed record ServerRevision(int Number, string Device, DateTimeOffset CreatedAt, int FileCount, long TotalSize,
    IReadOnlyList<WorkFile>? Files = null);

/// <summary>서버가 아는 내 작품. 아직 올린 것이 없으면 <c>Head</c>가 없다.</summary>
public sealed record ServerWork(string WorkId, string Name, DateTimeOffset CreatedAt, ServerRevision? Head = null);

public sealed record ServerWorkList(IReadOnlyList<ServerWork> Works);
public sealed record ServerBlob(string Sha256, long Size);

internal sealed record InviteCheckRequest(string Code);
internal sealed record DevSignInRequest(string Subject, string? DisplayName, string? InviteCode);
internal sealed record LoginRequest(string Provider, string RedirectUri, string CodeChallenge, string? InviteCode, string? DisplayName);
internal sealed record TokenRequest(string LoginId, string Code, string CodeVerifier);
internal sealed record PackageRef(string UploadId, long Size, string Sha256);
internal sealed record RegisterRequest(string Target, string PackageId, ServerListing Listing, PackageRef Package);
internal sealed record ProblemBody(string? Code = null, string? Detail = null, string? ItemId = null, string? WorkId = null, int? Head = null);
internal sealed record WorkRequest(string Name);
internal sealed record RevisionRequest(int Base, string Device, IReadOnlyList<WorkFile> Files);
internal sealed record HashList(IReadOnlyList<string> Hashes);

// 리플렉션 없이 읽고 쓴다. 폰 앱이 쓰지 않는 코드를 덜어 낼 때도 그대로 돈다.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ServerSession))]
[JsonSerializable(typeof(InviteCheck))]
[JsonSerializable(typeof(ServerItem))]
[JsonSerializable(typeof(ServerItemPage))]
[JsonSerializable(typeof(ServerAcquisition))]
[JsonSerializable(typeof(ServerAcquisitionList))]
[JsonSerializable(typeof(ServerUpload))]
[JsonSerializable(typeof(InviteCheckRequest))]
[JsonSerializable(typeof(DevSignInRequest))]
[JsonSerializable(typeof(ServerLogin))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(TokenRequest))]
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(ProblemBody))]
[JsonSerializable(typeof(ServerWork))]
[JsonSerializable(typeof(ServerWorkList))]
[JsonSerializable(typeof(ServerRevision))]
[JsonSerializable(typeof(ServerBlob))]
[JsonSerializable(typeof(WorkRequest))]
[JsonSerializable(typeof(RevisionRequest))]
[JsonSerializable(typeof(HashList))]
[JsonSerializable(typeof(SyncState))]
internal sealed partial class ServerJson : JsonSerializerContext;
