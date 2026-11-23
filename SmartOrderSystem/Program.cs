using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using SmartOrderSystem.Data;
using SmartOrderSystem.Services;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<BrevoSettings>(options =>
{
    var section = builder.Configuration.GetSection("BrevoSmtp");
    options.Host = section["Host"] ?? "smtp-relay.brevo.com";
    options.Port = int.TryParse(section["Port"], out var port) ? port : 587;
    options.Login = section["Username"] ?? string.Empty;
    options.SmtpKey = section["Password"] ?? string.Empty;
    options.SenderEmail = section["SenderEmail"] ?? string.Empty;
    options.SenderName = section["SenderName"] ?? "CJ Shoes";
});
builder.Services.AddScoped<IPromoEmailSender, BrevoEmailService>();
builder.Services.AddScoped<IEmailService, TransactionalEmailService>();
builder.Services.AddScoped<PromotionMailer>();
builder.Services.AddScoped<IReorderPointService, ReorderPointService>();
builder.Services.AddScoped<IAdminAlertService, AdminAlertService>();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection must be configured through user secrets or the environment.");
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)));

builder.Services.AddScoped<SmartOrderSystem.Services.INotificationService, SmartOrderSystem.Services.NotificationService>();
builder.Services.AddControllersWithViews();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("account-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.OnRejected = async (context, _) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsync("Too many login attempts. Please try again later.");
    };
});
builder.Services.AddSession(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.IdleTimeout = TimeSpan.FromMinutes(30);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await context.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    await DevelopmentAdminSeeder.SeedAsync(app.Services, app.Configuration, app.Logger);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseSession();
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}");

app.Run();
