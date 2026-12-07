using ImageMagick;
using Microsoft.AspNetCore.DataProtection;
using PhotoApi.Options;
using PhotoApi.Security;
using PhotoApi.Services;

var builder = WebApplication.CreateBuilder(args);

// Resizing must not spill ImageMagick's pixel cache to disk.
ResourceLimits.Disk = 0;

// Add services to the container.

var dataProtection = builder.Services.AddDataProtection().SetApplicationName("PhotoApi");
var keyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
if (!string.IsNullOrWhiteSpace(keyRingPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(keyRingPath, builder.Environment.ContentRootPath)));
}

builder.Services.AddOptions<OneDriveOptions>()
    .Bind(builder.Configuration.GetSection(OneDriveOptions.SectionName))
    .PostConfigure(o =>
    {
        if (o.Scopes.Length == 0) o.Scopes = OneDriveOptions.DefaultScopes;
        if (string.IsNullOrWhiteSpace(o.TokenCacheFile)) o.TokenCacheFile = OneDriveOptions.DefaultTokenCacheFile;
    })
    .Validate(o => !string.IsNullOrWhiteSpace(o.ClientId), "OneDrive:ClientId must be configured.")
    .ValidateOnStart();
builder.Services.AddOptions<PhotoCacheOptions>()
    .Bind(builder.Configuration.GetSection(PhotoCacheOptions.SectionName))
    .PostConfigure(o =>
    {
        if (o.AllowedExtensions.Length == 0) o.AllowedExtensions = PhotoCacheOptions.DefaultAllowedExtensions;
    })
    .Validate(o => !string.IsNullOrWhiteSpace(o.CachePath), "PhotoCache:CachePath must be configured.")
    .ValidateOnStart();

builder.Services.AddSingleton<OneDriveTokenProvider>();
builder.Services.AddHostedService<OneDriveSignInService>();
builder.Services.AddHttpClient<OneDriveClient>((sp, client) =>
{
    var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OneDriveOptions>>().Value;
    client.BaseAddress = new Uri(options.GraphBaseUrl);
    client.Timeout = TimeSpan.FromMinutes(5);
});
builder.Services.AddSingleton<PhotoCache>();
builder.Services.AddSingleton<PhotoPathProtector>();

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseRouting();
app.UseMiddleware<PrivateNetworkMiddleware>();
app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
