using System.Net;
using System.Text;
using CODGuard.OwnerPortal;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.RateLimiting;

var builder=WebApplication.CreateBuilder(args);
var port=Environment.GetEnvironmentVariable("PORT")??"8080";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
var config=builder.Configuration.GetSection("OwnerPortal");
string Required(string name)=>config[name] is { Length:>0 } value?value:throw new InvalidOperationException($"OwnerPortal:{name} must be configured.");
var hostedOnVercel=config["Hosting"]=="Vercel";
if (config["Hosting"] == "Vercel")
{
    var databaseUrl=config["DatabaseUrl"]??Environment.GetEnvironmentVariable("DATABASE_URL");
    if(string.IsNullOrWhiteSpace(databaseUrl))throw new InvalidOperationException("Connect a PostgreSQL database to the Vercel project.");
    builder.Services.AddSingleton<IApprovalStore>(_ => new PostgresApprovalStore(databaseUrl));
    builder.Services.AddSingleton<EnvironmentSigner>(_ => new EnvironmentSigner(Required("SigningPrivateKeyBase64"), Required("SigningKeyPassword")));
    builder.Services.AddSingleton<IApprovalSigner>(services => services.GetRequiredService<EnvironmentSigner>());
}
else
{
    var key=VaultSigner.ValidateKey(Required("SigningKeyUri"));
    builder.Services.AddSingleton<IApprovalStore>(_ => new ApprovalStore(Required("DatabasePath")));
    builder.Services.AddHttpClient("Vault",client=>client.Timeout=TimeSpan.FromSeconds(15))
        .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false})
        .AddTypedClient<IApprovalSigner>((client,_)=>new VaultSigner(client,key));
}
builder.Services.AddAuthentication(options=>{options.DefaultScheme=CookieAuthenticationDefaults.AuthenticationScheme;options.DefaultChallengeScheme=CookieAuthenticationDefaults.AuthenticationScheme;})
    .AddCookie(options=>
    {
        options.Cookie.Name="__Host-CODGuardOwner";options.Cookie.SecurePolicy=CookieSecurePolicy.Always;
        options.ExpireTimeSpan=TimeSpan.FromMinutes(30);options.SlidingExpiration=false;
        options.LoginPath="/login";options.AccessDeniedPath="/login";
    });
builder.Services.AddAuthorization(options=>options.AddPolicy("Owner",policy=>policy.RequireAuthenticatedUser().RequireClaim("owner","true")));
builder.Services.AddAntiforgery(options=>{options.Cookie.Name="__Host-CODGuardOwner-CSRF";options.Cookie.SecurePolicy=CookieSecurePolicy.Always;});
builder.Services.AddRateLimiter(options=>
{
    options.RejectionStatusCode=StatusCodes.Status429TooManyRequests;
    options.AddPolicy("owner-login",context=>RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString()??"unknown",
        _=>new FixedWindowRateLimiterOptions
        {
            PermitLimit=5,
            Window=TimeSpan.FromMinutes(15),
            QueueLimit=0,
            AutoReplenishment=true
        }));
});

var app=builder.Build();
app.UseExceptionHandler(error=>error.Run(context=>{context.Response.StatusCode=500;return context.Response.WriteAsync("The operation could not be completed. Check the owner portal configuration and try again.");}));
app.UseHsts();app.UseHttpsRedirection();
app.Use(async (context,next)=>
{
    context.Response.Headers.CacheControl="no-store";
    context.Response.Headers["Content-Security-Policy"]="default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";
    context.Response.Headers.XContentTypeOptions="nosniff";
    context.Response.Headers["Referrer-Policy"]="no-referrer";
    await next();
});
app.UseRouting();app.UseRateLimiter();
app.UseAuthentication();app.UseAuthorization();
app.MapGet("/portal.css",()=>Results.Text(PortalPage.Style,"text/css"));
app.MapGet("/login",(HttpContext context,IAntiforgery antiforgery)=>LoginPage(context,antiforgery));
app.MapPost("/login",async (HttpContext context,IAntiforgery antiforgery)=>
{
    if(!await antiforgery.IsRequestValidAsync(context))return Results.BadRequest("Reload the page and try again.");
    var form=await context.Request.ReadFormAsync(context.RequestAborted);
    var expected=Encoding.UTF8.GetBytes(Required("OwnerPassword"));
    var supplied=Encoding.UTF8.GetBytes(form["password"].ToString());
    if(expected.Length!=supplied.Length||!CryptographicOperations.FixedTimeEquals(expected,supplied))
        return LoginPage(context,antiforgery,"Password did not match.",401);
    var identity=new ClaimsIdentity([new Claim("owner","true")],CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,new ClaimsPrincipal(identity));
    return Results.Redirect("/");
}).RequireRateLimiting("owner-login");
var admin=app.MapGroup("").RequireAuthorization("Owner");
admin.MapGet("/",(HttpContext context,IAntiforgery antiforgery,IApprovalStore store)=>
{
    var search=context.Request.Query["device"].ToString().Trim();
    if(search.Length==0)return Render(context,antiforgery,store);
    return Guid.TryParse(search,out var device)&&device!=Guid.Empty
        ?Render(context,antiforgery,store,device:device)
        :Render(context,antiforgery,store,"Enter a valid Device ID to search approvals.",400);
});
admin.MapPost("/approve",async (HttpContext context,IAntiforgery antiforgery,IApprovalStore store,IApprovalSigner signer)=>
{
    if(!await antiforgery.IsRequestValidAsync(context))return Results.BadRequest("Invalid request token. Reopen the approval page.");
    var form=await context.Request.ReadFormAsync(context.RequestAborted);
    if(!Guid.TryParse(form["device"],out var device)||device==Guid.Empty)return Render(context,antiforgery,store,"Enter a valid Device ID.",400);
    string kind=form["kind"].ToString();
    if(kind is not ("trial" or "paid"))return Results.BadRequest("Choose a license type.");
    try
    {
        var approval=await store.IssueAsync(form["customer"].ToString(),device,kind=="trial",signer,context.RequestAborted);
        return Results.Redirect($"/license/{approval.Id:D}");
    }
    catch(ArgumentException ex){return Render(context,antiforgery,store,ex.Message,400,device);}
});
admin.MapGet("/license/{id:guid}",(Guid id,IApprovalStore store)=>store.Download(id) is string envelope
    ?Results.File(Encoding.UTF8.GetBytes(envelope),"application/octet-stream",$"CODGuard-{id.ToString("N")[..12]}.codguard"):Results.NotFound());
admin.MapPost("/signout",async (HttpContext context,IAntiforgery antiforgery)=>
{
    if(!await antiforgery.IsRequestValidAsync(context))return Results.BadRequest("Invalid request token.");
    return Results.SignOut(new AuthenticationProperties{RedirectUri="/signed-out"},[CookieAuthenticationDefaults.AuthenticationScheme]);
});
app.MapGet("/signed-out",()=>Results.Text("Signed out. Close this browser tab when finished."));
app.Run();

static IResult Render(HttpContext context,IAntiforgery antiforgery,IApprovalStore store,string? error=null,int code=200,Guid? device=null)
{
    var tokens=antiforgery.GetAndStoreTokens(context);
    return Results.Content(PortalPage.Render(tokens.FormFieldName,tokens.RequestToken!,store.Recent(device),error,device),"text/html; charset=utf-8",statusCode:code);
}

static IResult LoginPage(HttpContext context,IAntiforgery antiforgery,string? error=null,int code=200)
{
    var tokens=antiforgery.GetAndStoreTokens(context);
    var message=error is null?"":$"<p role=\"alert\" style=\"color:#a32\">{WebUtility.HtmlEncode(error)}</p>";
    var page=$$"""
        <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>CODGuard Owner Sign-in</title><link rel="stylesheet" href="/portal.css">
        <header>CODGuard LK</header><main><h1>Owner sign-in</h1><p>Sign in to manage device approvals.</p>{{message}}
        <section><form method="post" action="/login"><input type="hidden" name="{{WebUtility.HtmlEncode(tokens.FormFieldName)}}" value="{{WebUtility.HtmlEncode(tokens.RequestToken!)}}">
        <label for="password">Owner password</label><input id="password" name="password" type="password" autocomplete="current-password" required>
        <button type="submit">Sign in</button></form></section></main></html>
        """;
    return Results.Content(page,"text/html; charset=utf-8",statusCode:code);
}

internal static class PortalPage
{
    public const string Style="""
        :root{font-family:system-ui,sans-serif;color:#173247;background:#eff5f6;color-scheme:light}
        body{margin:0}header{background:#102c3b;color:#fff;padding:18px max(20px,calc((100% - 880px)/2));white-space:nowrap;font-weight:700}
        main{max-width:880px;margin:auto;padding:25px 18px 55px}h1{margin:.2em 0 .3em;font-size:clamp(1.8rem,6vw,2.45rem);letter-spacing:-.045em}
        section{background:#fff;border:1px solid #dbe7eb;border-radius:16px;padding:clamp(16px,4vw,28px);margin:20px 0}
        h2{margin-top:0;font-size:1.2rem}p,small{color:#536979}label{display:block;font-weight:650;margin:15px 0 6px}
        input,select,button{font:inherit;border-radius:8px}input,select{width:100%;box-sizing:border-box;padding:12px;border:1px solid #bccfd5;background:#fbfdfd;color:#173247}
        button{background:#087b69;color:#fff;padding:12px 18px;border:0;font-weight:700;margin-top:19px;cursor:pointer}a{color:#006c60;font-weight:650}
        ul{list-style:none;margin:0;padding:0}li{border-top:1px solid #e1e9ed;padding:13px 0;display:flex;gap:12px;align-items:center;justify-content:space-between;flex-wrap:wrap;overflow-wrap:anywhere}
        small{display:block;margin-top:4px}.error{background:#fff2ef;padding:12px;border-radius:8px;color:#8d3028}footer{font-size:.85rem;color:#526777}
        """;
    public static string Render(string field,string token,IReadOnlyList<Approval> approvals,string? error,Guid? device)
    {
        static string H(string value)=>WebUtility.HtmlEncode(value);
        var empty=device.HasValue?"No approvals found for this Device ID.":"No licenses issued yet.";
        var entries=string.Join("",approvals.Select(item=>$"<li><div><strong>{H(item.Customer)}</strong><small>{(item.Trial?$"Trial · ends {item.ExpiresOn:yyyy-MM-dd}":"Paid · device-bound")} · {item.Issued:yyyy-MM-dd}<br>{item.Device:D}</small></div><a href=\"/license/{item.Id:D}\">Download</a></li>"));
        return $$"""
            <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>CODGuard Owner</title><link rel="stylesheet" href="/portal.css">
            <header>CODGuard LK</header><main><h1>Device approvals</h1><p>Issue a license and send the downloaded file to your customer.</p>
            {{(error is null?"":$"<p class=\"error\" role=\"alert\">{H(error)}</p>")}}
            <section><h2>Approve a device</h2><form method="post" action="/approve"><input type="hidden" name="{{H(field)}}" value="{{H(token)}}">
            <label for="customer">Business or customer name</label><input id="customer" name="customer" maxlength="200" required>
            <label for="device">Device ID</label><input id="device" name="device" maxlength="36" required autocapitalize="off" spellcheck="false">
            <label for="kind">License</label><select id="kind" name="kind" required><option value="">Choose a license</option><option value="trial">Free 14-day trial</option><option value="paid">Paid device license</option></select>
            <button type="submit">Issue and download</button></form></section>
            <section><h2>{{(device.HasValue?"Matching approvals":"Recent approvals")}}</h2>
            <form method="get" action="/"><label for="search-device">Find approvals by Device ID</label>
            <input id="search-device" name="device" value="{{device?.ToString("D")}}" maxlength="36" required autocapitalize="off" spellcheck="false">
            <button type="submit">Search</button>{{(device.HasValue?" <a href=\"/\">Show recent approvals</a>":"")}}</form>
            {{(entries.Length==0?$"<p>{empty}</p>":$"<ul>{entries}</ul>")}}</section>
            <footer><form method="post" action="/signout"><input type="hidden" name="{{H(field)}}" value="{{H(token)}}"><button type="submit">Sign out</button></form></footer></main></html>
            """;
    }
}
