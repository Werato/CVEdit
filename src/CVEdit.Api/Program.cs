using System.Text;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 262144);
builder.Services.AddHttpClient("pdf", c => {
    c.BaseAddress = new Uri(builder.Configuration["Pdf:BaseUrl"] ?? "http://gotenberg:3000/");
    c.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
var app = builder.Build();
var renderer = new TemplateRenderer();
app.UseSwagger();
app.UseSwaggerUI();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/v1/templates", () => new[] { "professional", "cover-letter" });
app.MapPost("/api/v1/cv/html", (Resume cv) => Valid(cv) ? Results.Content(renderer.RenderCv(cv), "text/html", Encoding.UTF8) : Results.BadRequest("Invalid resume"));
app.MapPost("/api/v1/cv/pdf", async (Resume cv, IHttpClientFactory clients, CancellationToken ct) =>
    Valid(cv) ? await Pdf(renderer.RenderCv(cv), "resume.pdf", clients, ct) : Results.BadRequest("Invalid resume"));
app.MapPost("/api/v1/cover-letter/pdf", async (Letter letter, IHttpClientFactory clients, CancellationToken ct) =>
    !string.IsNullOrWhiteSpace(letter.Name) && !string.IsNullOrWhiteSpace(letter.Body)
    ? await Pdf(renderer.RenderLetter(letter), "cover-letter.pdf", clients, ct)
    : Results.BadRequest("Invalid letter"));
app.Run();

static bool Valid(Resume cv) => !string.IsNullOrWhiteSpace(cv.Name) && cv.Name.Length <= 200 &&
    (cv.Experience?.All(x => x is not null) ?? true) && (cv.Projects?.All(x => x is not null) ?? true);
static async Task<IResult> Pdf(string html, string name, IHttpClientFactory clients, CancellationToken ct) {
    using var form = new MultipartFormDataContent();
    using var file = new ByteArrayContent(Encoding.UTF8.GetBytes(html));
    file.Headers.ContentType = new("text/html");
    form.Add(file, "files", "index.html");
    form.Add(new StringContent("true"), "preferCssPageSize");
    try {
        using var response = await clients.CreateClient("pdf").PostAsync("forms/chromium/convert/html", form, ct);
        if (!response.IsSuccessStatusCode) return Results.Problem("PDF renderer failed", statusCode:502);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (!bytes.AsSpan().StartsWith("%PDF-"u8)) return Results.Problem("Invalid PDF response", statusCode:502);
        return Results.File(bytes, "application/pdf", name);
    } catch (HttpRequestException) { return Results.Problem("PDF renderer unavailable", statusCode:502); }
      catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Results.Problem("PDF renderer timed out", statusCode:504); }
}
record Resume(string Name, string? Title, string? Contact, string? Summary, string[]? Skills, Experience[]? Experience, string[]? Education, string[]? Languages, Project[]? Projects = null, string[]? Certifications = null);
record Project(string? Name, string? Description, string[]? Technologies, string? Url);
record Experience(string? Role, string? Company, string? Period, string[]? Highlights);
record Letter(string Name, string? Recipient, string Body);
