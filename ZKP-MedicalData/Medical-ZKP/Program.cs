using Medical_ZKP.Services;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<ProverService>();
builder.Services.AddSingleton<VerifierService>();
builder.Services.AddSingleton<Medical_ZKP.Services.Optimised.ProverService>();
builder.Services.AddSingleton<Medical_ZKP.Services.Optimised.VerifierService>();
builder.Services.AddSingleton<AuthorityRegistry>();
builder.Services.AddSingleton<IssuerService>(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    return new IssuerService(
        sp.GetRequiredService<Medical_ZKP.Services.Optimised.ProverService>(),
        sp.GetRequiredService<AuthorityRegistry>(),
        cfg["Issuer:Id"],
        cfg["Issuer:Seed"]);
});
builder.Services.AddSingleton<PdfParserService>();
builder.Services.AddSingleton<PdfSignatureVerifier>();
builder.Services.AddSingleton<FhirParserService>();

var groth16BaseUrl = builder.Configuration["Groth16:ServiceUrl"] ?? "http://localhost:3001";
builder.Services.AddHttpClient<Groth16ProverService>(client =>
{
    client.BaseAddress = new Uri(groth16BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient<Groth16VerifierService>(client =>
{
    client.BaseAddress = new Uri(groth16BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddControllers();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll",
        builder =>
        {
            builder.AllowAnyOrigin()
                   .AllowAnyMethod()
                   .AllowAnyHeader();
        });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Medical ZKP API", Version = "v1" });
});

var app = builder.Build();

{
    var registry = app.Services.GetRequiredService<AuthorityRegistry>();
    foreach (var entry in app.Configuration.GetSection("TrustedAuthorities").GetChildren())
    {
        var id = entry["AuthorityId"];
        var key = entry["PublicKeyB64"];
        if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(key))
        {
            try { registry.Trust(id, key); }
            catch {  }
        }
    }
    _ = app.Services.GetRequiredService<IssuerService>();
}

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Medical ZKP API v1");
    c.RoutePrefix = string.Empty;
});

app.UseCors("AllowAll");

app.UseHttpsRedirection();

app.MapControllers();

app.Run();

