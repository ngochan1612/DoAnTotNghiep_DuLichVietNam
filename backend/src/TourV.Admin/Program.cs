using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.FileProviders;
using TourV.Domain.Users;
using TourV.Application;
using TourV.Infrastructure;
using TourV.Infrastructure.Jobs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddTourVIdentity().AddSignInManager();
builder.Services.AddTourVJobs(builder.Configuration, runServer: false); // jobs run in the API process
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1)); // a locked admin is signed out within a minute
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/Login";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
    o.Cookie.Name = "tourv_admin";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

// The whole admin site requires the Admin role; only the login page is anonymous.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireRole(Roles.Admin).Build());

builder.Services.AddControllersWithViews(o => o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute()));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// Uploaded images (receipts, avatars, posts) when Cloudinary is not configured: the same folder as the API.
// Placed after UseAuthorization so the fallback policy (Admin role) also protects these files.
var mediaPath = app.Configuration["Media:LocalPath"] ?? TourV.Infrastructure.Media.MediaOptions.DefaultLocalPath;
Directory.CreateDirectory(mediaPath);
app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(mediaPath), RequestPath = "/media" });

app.MapStaticAssets().AllowAnonymous();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
