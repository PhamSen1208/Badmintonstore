using BadmintonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using BadmintonStores.Infrastructure.Seed;
using BadmintonStores.Api.Middlewares;
using BadmintonStores.Application.Interfaces;
using BadmintonStores.Infrastructure.Services;
using BadmintonStores.Application.Common.Settings;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;


var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();



builder.Services.AddControllers();

builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<VnPaySettings>(builder.Configuration.GetSection("VnPay"));
builder.Services.AddHttpClient("VnPay", client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});
var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtSettings>();

// Kiểm tra cấu hình JWT
if(jwtSettings == null || string.IsNullOrWhiteSpace(jwtSettings.SecretKey))
{
    throw new InvalidOperationException("Chưa thiết lập JWT settings. Vui lòng kiểm tra lại file appsettings.json");
}

// Thiết lập Authentication với JWT Bearer
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey));
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true, // Xác thực nhà phát hành token
            ValidIssuer = jwtSettings.Issuer,

            ValidateAudience = true, // Xác thực đối tượng nhận token
            ValidAudience = jwtSettings.Audience,

            ValidateIssuerSigningKey = true, // Xác thực khóa ký token
            IssuerSigningKey = signingKey,

            ValidateLifetime = true, // Xác thực thời gian tồn tại của token
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddCors(options => {
    options.AddPolicy("Frontend", policy =>{
        policy
            .WithOrigins("http://localhost:5173")
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials();
    });
});

builder.Services.AddAuthorization();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IOrderService, OrderService>(); // Đăng ký OrderService với DI container
builder.Services.AddScoped<IVnPayService, VnPayService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IProductVariantService, ProductVariantService>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<IWarehouseService, WarehouseService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IPasswordHasherService, PasswordHasherService>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();
builder.Services.AddScoped<IInventoryTransactionService, InventoryTransactions>();
builder.Services.AddScoped<IWishListService, WishlistService>();
builder.Services.AddScoped<IProductReviewService, ProductReviewService>();
builder.Services.AddScoped<ICouponService, CouponService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();


var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await dbContext.Database.MigrateAsync(); // Tự động áp dụng các migration khi ứng dụng khởi động
    await DbSeeder.SeedAsync(dbContext); // Gọi phương thức seed dữ liệu
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// Configure the HTTP request pipeline.
app.UseMiddleware<ExceptionHandlingMiddleware>();

// if (app.Environment.IsDevelopment())
// {
//     app.MapOpenApi();
// }

app.UseHttpsRedirection();
app.UseCors("Frontend");
var uploadsPath = Path.Combine(builder.Environment.ContentRootPath, "wwwroot","uploads");
if(!Directory.Exists(uploadsPath))
{
    Directory.CreateDirectory(uploadsPath);
}
app.UseStaticFiles(); // Cho wwwroot mặc định
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(uploadsPath),
    RequestPath = "/uploads"
});
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
//dotnet user-secrets list --project .\BadmintonStores.Api

