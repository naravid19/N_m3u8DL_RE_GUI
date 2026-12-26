#nullable enable
using Microsoft.Extensions.DependencyInjection;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

// Cleanup disposes the services that every MainWindow of the other tests uses: run with them, not beside them.
[Collection("LocalizationSharedState")]
public class ViewModelLocatorTests
{
    [Fact]
    public void ServiceProvider_ShouldResolveAllRegisteredServices()
    {
        var provider = ViewModelLocator.ServiceProvider;

        Assert.NotNull(provider);
        Assert.NotNull(provider.GetService<IDownloadService>());
        Assert.NotNull(provider.GetService<IUtilityService>());
        Assert.NotNull(provider.GetService<IDragDropService>());
        Assert.NotNull(provider.GetService<IConfigService>());
        Assert.NotNull(provider.GetService<IBatchScriptService>());
    }

    [Fact]
    public void DownloadServiceFactory_ReturnsNewInstances()
    {
        var provider = ViewModelLocator.ServiceProvider;
        var factory = provider.GetService<System.Func<IDownloadService>>();

        Assert.NotNull(factory);
        var instance1 = factory!();
        var instance2 = factory();

        Assert.NotNull(instance1);
        Assert.NotNull(instance2);
        Assert.NotSame(instance1, instance2);
    }

    [Fact]
    public void ResolvedLanguageServiceIsTheSameInstanceAsTheStaticDefault()
    {
        // A second, un-synced LanguageService would have its own CurrentLanguage
        // (always "en-US") and its own LanguageChanged that never fires when the
        // user actually switches languages -- a future component injecting
        // ILanguageService would silently show stale text with no error and no
        // test failure. Proving reference equality is the only check that rules
        // that out; equal *values* on two different instances would not.
        var resolved = ViewModelLocator.ServiceProvider.GetService<ILanguageService>();

        Assert.Same(LanguageService.Default, resolved);
    }

    [Fact]
    public void Cleanup_ShouldExecuteWithoutThrowing()
    {
        var exception = Record.Exception(() => ViewModelLocator.Cleanup());
        ViewModelLocator.Initialize();   // the tests after this one need the services
        Assert.Null(exception);
    }
}
