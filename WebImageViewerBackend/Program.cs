using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Ruifei.ImageDtoOps;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace WebApplicationConfigTest;

public class Program
{
    public static void Main(string[] args)
    {

        var builder = WebApplication.CreateBuilder(args);
        var config = AppGlobal.Config = builder.Configuration
          .SetBasePath(Directory.GetCurrentDirectory())
          .AddJsonFile("appsettings.json", optional: true)
          .Build();

        var services = builder.Services;
        //IFreeSql fsql = AppGlobal.Orm = new FreeSql.FreeSqlBuilder().Build();
        //services.AddSingleton<IFreeSql>(fsql);

        services.AddControllers().AddNewtonsoftJson(options =>
        {
            options.SerializerSettings.ContractResolver = new DefaultContractResolver();
            options.SerializerSettings.NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore;
            options.SerializerSettings.MissingMemberHandling = Newtonsoft.Json.MissingMemberHandling.Ignore;
            options.SerializerSettings.DateTimeZoneHandling = Newtonsoft.Json.DateTimeZoneHandling.Utc;
        });


        services.AddMemoryCache().AddDistributedMemoryCache().AddHttpContextAccessor();

        //注册Swagger生成器，定义一个和多个Swagger 文档
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "web.test", Version = "v1" });
        });

        builder.WebHost.ConfigureKestrel((context, serverOptions) =>
        {
            var kestrelSection = context.Configuration.GetSection("Kestrel");
            serverOptions.Configure(kestrelSection);
            serverOptions.Listen(IPAddress.Any, 5000);
        });

        services.AddMvc(options =>
        {
            options.EnableEndpointRouting = true;
        });

        services.Configure<BrotliCompressionProviderOptions>(options =>
        {
            options.Level = CompressionLevel.Fastest;
        });

        services.AddCors(options =>
        {
            options.AddPolicy("default",
              builder =>
              {
                  builder.WithOrigins("*")
            .AllowAnyHeader()
            .AllowAnyMethod();
              });
        });
        services.AddHttpContextAccessor();

        services.AddMemoryCache().AddDistributedMemoryCache().AddHttpContextAccessor();
        ServiceProvider provider = services.BuildServiceProvider();
        var app = builder.Build();
        AppGlobal.Ioc = app.Services;

        Task.Run(() =>
        {
            LoadHugeImage();
        });

        app.UseSwagger();
        app.UseSwaggerUI(c => c.SwaggerEndpoint("v1/swagger.json", "v1"));

        app.MapControllers();
        app.MapControllerRoute("default", "{controller=System}/{action=Index}/{id?}");
        app.Use(async (context, next) =>
        {
            context.Request.EnableBuffering();
            await next();
        });
        app.UseCors("default");
        app.UseExceptionMiddleware();
        app.UseBodyOrDefaultModelBinder();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.Run();
    }


    private static unsafe void LoadHugeImage()
    {
        // 只在调试模式下自动加载默认图像
#if DEBUG
        try
        {
            string defaultDir = "F:/照片";
            string rawFile = Path.Combine(defaultDir, "8bit2.raw");
            string jsonFile = Path.Combine(defaultDir, "8bit2.json");

            if (!File.Exists(rawFile) || !File.Exists(jsonFile))
                return;

            // 读取JSON配置
            string jsonContent = File.ReadAllText(jsonFile);
            var imageInfo = JsonConvert.DeserializeObject<ImageInfo>(jsonContent);

            if (imageInfo == null)
                return;

            if (!IsValidRawImageFile(rawFile, imageInfo))
                return;

            // 加载RAW文件
            var memoryInfo = BigMemory.ReadFromFile(rawFile);
            void* sourcePtr = memoryInfo.Point.ToPointer();

            // 创建ImageDataDto
            var imageDto = new ImageDataDto
            {
                Image = new IntPtr(sourcePtr),
                ImageWidth = imageInfo.imageWidth,
                ImageHeight = imageInfo.imageHeight,
                ImageDepth = imageInfo.imageDepth,
                RealDepth = imageInfo.realDepth,
                ImageChannel = imageInfo.imageChannel,
                StrideBytesPerRow = imageInfo.imageWidth * (imageInfo.imageDepth / 8) * imageInfo.imageChannel
            };

            Global.Image = imageDto;
        }
        catch
        {
            // 加载失败时忽略，等待通过API加载
        }
#endif
    }

    private static bool IsValidRawImageFile(string filePath, ImageInfo imageInfo)
    {
        if (imageInfo.imageWidth <= 0 || imageInfo.imageHeight <= 0)
            return false;

        if (imageInfo.imageDepth is not (8 or 16))
            return false;

        if (imageInfo.imageChannel != 1)
            return false;

        if (imageInfo.realDepth > 0 && imageInfo.realDepth > imageInfo.imageDepth)
            return false;

        long expectedBytes;
        try
        {
            expectedBytes = checked((long)imageInfo.imageWidth * imageInfo.imageHeight * imageInfo.imageChannel * (imageInfo.imageDepth / 8L));
        }
        catch (OverflowException)
        {
            return false;
        }

        return new FileInfo(filePath).Length == expectedBytes;
    }
}
