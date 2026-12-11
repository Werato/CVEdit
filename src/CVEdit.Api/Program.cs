using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.ComponentModel.DataAnnotations;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 262144);
builder.Services.AddHttpClient("pdf", c => {
    c.BaseAddress = new Uri(builder.Configuration["Pdf:BaseUrl"] ?? "http://gotenberg:3000/");
    c.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
var app = builder.Build();
app.UseSwagger();
app.UseSwaggerUI();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/v1/templates", () => new[] { "professional", "cover-letter" });
app.MapPost("/api/v1/cv/html", (Resume cv) => Valid(cv) ? Results.Content(RenderCv(cv), "text/html", Encoding.UTF8) : Results.BadRequest("Invalid resume"));
app.MapPost("/api/v1/cv/pdf", async (Resume cv, IHttpClientFactory clients, CancellationToken ct) =>
    Valid(cv) ? await Pdf(RenderCv(cv), "resume.pdf", clients, ct) : Results.BadRequest("Invalid resume"));
app.MapPost("/api/v1/cover-letter/pdf", async (Letter letter, IHttpClientFactory clients, CancellationToken ct) =>
    !string.IsNullOrWhiteSpace(letter.Name) && !string.IsNullOrWhiteSpace(letter.Body)
    ? await Pdf(Page(E(letter.Name), "<h1>" + E(letter.Name) + "</h1><p>" + E(letter.Recipient) + "</p><div class='body'>" + E(letter.Body) + "</div>"), "cover-letter.pdf", clients, ct)
    : Results.BadRequest("Invalid letter"));
app.Run();

static string E(string? value) => HtmlEncoder.Default.Encode(value ?? "");
static bool Valid(Resume cv) => !string.IsNullOrWhiteSpace(cv.Name) && cv.Name.Length <= 200 &&
    (cv.Experience?.All(x => x is not null) ?? true) && (cv.Projects?.All(x => x is not null) ?? true);
static string Page(string title, string body) => """
<!doctype html><html lang="en"><head><meta charset="utf-8"><title>
""" + title + """
</title><style>@page{size:A4;margin:16mm}body{font:11pt Arial,sans-serif;color:#222;line-height:1.4}h1{font-size:24pt;margin:0;text-transform:uppercase}h2{font-size:13pt;border-bottom:1px solid #222;margin-top:18px;text-transform:uppercase}h3{font-size:11pt;margin-bottom:2px}p{margin:5px 0}.body{white-space:pre-wrap;overflow-wrap:anywhere}article{break-inside:avoid}ul{padding-left:20px}</style></head><body>
""" + body + "</body></html>";
static string Section(string title, string body) => string.IsNullOrWhiteSpace(body) ? "" : "<h2>"+E(title)+"</h2>"+body;
static string List(string[]? items) => items is {Length: > 0} ? "<ul>"+string.Concat(items.Select(x=>"<li>"+E(x)+"</li>"))+"</ul>" : "";
static string RenderCv(Resume cv) => Page(E(cv.Name), "<h1>"+E(cv.Name)+"</h1><p>"+E(cv.Title)+"</p><p>"+E(cv.Contact)+"</p>"+
    Section("Professional summary", string.IsNullOrWhiteSpace(cv.Summary) ? "" : "<div class='body'>"+E(cv.Summary)+"</div>")+
    Section("Technical skills", List(cv.Skills))+
    Section("Experience", string.Concat((cv.Experience ?? []).Select(x=>"<article><h3>"+E(x.Role)+" — "+E(x.Company)+"</h3><p>"+E(x.Period)+"</p>"+List(x.Highlights)+"</article>")))+
    Section("Selected Engineering Projects", string.Concat((cv.Projects ?? []).Select(x=>"<article><h3>"+E(x.Name)+"</h3><p>"+E(x.Description)+"</p>"+List(x.Technologies)+"<p>"+E(x.Url)+"</p></article>")))+
    Section("Education", List(cv.Education))+Section("Certifications", List(cv.Certifications))+Section("Languages", List(cv.Languages)));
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
