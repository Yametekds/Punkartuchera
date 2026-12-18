using Punkartuchera.Core.Storage;

namespace Punkartuchera.Core.Tests;

public class PendingPhotosTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private readonly InMemoryPhotoStore _store = new();

    private async Task<string> StoreAsync(PendingPhotos pending)
    {
        var key = await _store.SaveAsync(Jpeg, "image/jpeg");
        pending.Add(key);
        return key;
    }

    [Fact]
    public async Task Leaving_without_saving_deletes_every_new_photo()
    {
        var pending = new PendingPhotos(_store);
        var first = await StoreAsync(pending);
        var second = await StoreAsync(pending);

        await pending.DisposeAsync();

        Assert.Null(await _store.GetAsync(first));
        Assert.Null(await _store.GetAsync(second));
    }

    [Fact]
    public async Task Saving_keeps_the_photos_in_use_and_deletes_the_rest()
    {
        var pending = new PendingPhotos(_store);
        var replaced = await StoreAsync(pending);
        var chosen = await StoreAsync(pending);

        await pending.KeepAsync([chosen, null]);

        Assert.Null(await _store.GetAsync(replaced));
        Assert.NotNull(await _store.GetAsync(chosen));
    }

    [Fact]
    public async Task Leaving_after_saving_deletes_nothing_else()
    {
        var pending = new PendingPhotos(_store);
        var chosen = await StoreAsync(pending);

        await pending.KeepAsync([chosen]);
        await pending.DisposeAsync();

        Assert.NotNull(await _store.GetAsync(chosen));
    }

    [Fact]
    public async Task Photos_that_were_already_there_are_never_deleted()
    {
        var old = await _store.SaveAsync(Jpeg, "image/jpeg");
        var pending = new PendingPhotos(_store);
        await StoreAsync(pending);

        await pending.KeepAsync([]);
        await pending.DisposeAsync();

        Assert.NotNull(await _store.GetAsync(old));
    }
}
