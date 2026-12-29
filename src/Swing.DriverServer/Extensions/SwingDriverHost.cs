using System;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Domain;
using Swing.DriverServer.Middlewares;

namespace Swing.DriverServer.Extensions;

/// <summary>
/// Builds the web application of the driver.
/// </summary>
public static class SwingDriverHost
{
    #region *** Constants    ***
    // The policy that lets browser tools, such as an inspector, call the driver.
    private const string CorsPolicy = "CorsPolicy";
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Builds the application without starting it.
    /// </summary>
    /// <param name="arguments">The command line, which can override every setting.</param>
    /// <param name="url">The address to listen on.</param>
    /// <returns>The application.</returns>
    public static WebApplication NewApplication(string[] arguments, string url)
    {
        // Read the settings next to the program, because a service starts in another folder.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(SwingDriverHost).Assembly.GetName().Name,
            Args = arguments,
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.WebHost.UseUrls(url);
        AddServices(builder);

        // Put the error handling after the routing, because it needs the session of the route.
        var application = builder.Build();
        application.UseCors(CorsPolicy);
        application.UseSwagger();
        application.UseSwaggerUI(i => i.SwaggerEndpoint(
            "/swagger/v4/swagger.json",
            "SwingDriver Server v4"
        ));
        application.UseMiddleware<ErrorHandlingMiddleware>();
        application.UseRouting();
        application.MapControllers();

        return application;
    }

    /// <summary>
    /// Waits until a process ends and stops the driver then.
    /// </summary>
    /// <param name="processId">The process. One that does not run stops the driver at once.</param>
    /// <param name="lifetime">The lifetime of the driver.</param>
    /// <returns>A task that completes when the driver was asked to stop.</returns>
    public static async Task WaitProcessAsync(int processId, IHostApplicationLifetime lifetime)
    {
        ArgumentNullException.ThrowIfNull(argument: lifetime);

        // Wait for the owner, and stop waiting when the driver ends first.
        try
        {
            using var process = Process.GetProcessById(processId);
            await process.WaitForExitAsync(lifetime.ApplicationStopping).ConfigureAwait(false);
        }
        catch (Exception e) when (e is ArgumentException or OperationCanceledException)
        {
            // The process is already gone, or the driver stops anyway.
        }

        lifetime.StopApplication();
    }

    /// <summary>
    /// Writes the name and the links of the driver to the console.
    /// </summary>
    /// <param name="version">The version of the driver.</param>
    public static void WriteLogo(string version)
    {
        Console.WriteLine();
        Console.WriteLine("  Swing Driver Server");
        Console.WriteLine("  WebDriver Implementation for Java Swing");
        Console.WriteLine();
        Console.WriteLine($"  Version:           {version}");
        Console.WriteLine("  W3C Documentation: https://www.w3.org/TR/webdriver/");
        Console.WriteLine("  Open API:          /swagger");
        Console.WriteLine();
    }

    // Registers the controllers, the document of the routes, the settings and the domain.
    private static void AddServices(WebApplicationBuilder builder)
    {
        builder.Services.AddRouting(i => i.LowercaseUrls = true);
        builder
            .Services
            .AddControllers()
            .AddApplicationPart(typeof(SwingDriverHost).Assembly)
            .ConfigureApiBehaviorOptions(i => i.InvalidModelStateResponseFactory = ErrorHandlingMiddleware.NewBadRequest)
            .AddJsonOptions(i =>
            {
                i.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
                i.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            });
        builder.Services.AddSwaggerGen(i =>
        {
            var information = new OpenApiInfo
            {
                Title = "SwingDriver Server",
                Version = "v4"
            };
            i.SwaggerDoc("v4", information);
            i.EnableAnnotations();
        });
        builder.Services.AddCors(i => i.AddPolicy(
            CorsPolicy,
            policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()
        ));

        // One instance each: the sessions live here, and the container disposes them when the server stops.
        var agentSettings = builder.Configuration.GetSection("SwingAgent").Get<SwingAgentSettings>();
        var driverSettings = builder.Configuration.GetSection(SwingDriverSettings.SectionName).Get<SwingDriverSettings>();
        builder.Services.AddSingleton(agentSettings ?? new SwingAgentSettings());
        builder.Services.AddSingleton(driverSettings ?? new SwingDriverSettings());
        builder.Services.AddSingleton<ISwingApplicationHost, SwingApplicationHost>();
        builder.Services.AddSingleton<SessionsRepository>();
        builder.Services.AddSingleton<ControlsRepository>();
        builder.Services.AddSingleton<ElementsRepository>();
        builder.Services.AddSingleton<WindowsRepository>();
    }
    #endregion
}
