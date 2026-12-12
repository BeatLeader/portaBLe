using Amazon;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;
using portaBLe.DB;

namespace portaBLe.Services;

// The S3 bucket the website gets its databases from (databases.json), each with its Top Scores cache next to it
public static class S3Storage
{
    private const string Bucket = "portabledbs";
    private const string CacheSuffix = ".topscores.bin";

    // Uploads a database under a new name, with its Top Scores cache. The name is also written to wwwroot/current_db_name.txt.
    public static async Task<string> UploadDatabaseAsync(string path, string webRootPath)
    {
        var name = $"db-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}.db";
        using (var client = CreateClient()) await new TransferUtility(client).UploadAsync(path, Bucket, name);
        await UploadTopScoresCacheAsync(path, name);
        await File.WriteAllTextAsync(Path.Combine(webRootPath, "current_db_name.txt"), name);
        return name;
    }

    // Uploads a database's Top Scores cache next to it, built first if it's missing or of another version of the database
    // (the website rejects those). It's matched by content, so a copy of the database under another name can use it.
    public static async Task UploadTopScoresCacheAsync(string databasePath, string databaseName)
    {
        using (var context = await Databases.OpenAsync(databasePath)) await TopScoresCache.EnsureCurrentAsync(context);
        using var client = CreateClient();
        await new TransferUtility(client).UploadAsync(TopScoresCache.CachePathOf(databasePath), Bucket, databaseName + CacheSuffix);
        Console.WriteLine($"Uploaded {databaseName}{CacheSuffix}");
    }

    public static Task<bool> DownloadDatabaseAsync(string name, string localPath) => DownloadAsync(name, localPath);

    public static Task<bool> DownloadTopScoresCacheAsync(string databaseName, string localPath) => DownloadAsync(databaseName + CacheSuffix, localPath);

    // False when there's no such file. Downloaded under a temporary name, so an interrupted download isn't taken for the file.
    private static async Task<bool> DownloadAsync(string key, string localPath)
    {
        var partial = localPath + ".part";
        try
        {
            using var client = CreateClient();
            using (var response = await client.GetObjectAsync(new GetObjectRequest { BucketName = Bucket, Key = key }))
            using (var file = File.Create(partial))
            {
                await response.ResponseStream.CopyToAsync(file);
            }
            File.Move(partial, localPath, overwrite: true);
            return true;
        }
        catch (AmazonS3Exception e) when (e.ErrorCode == "NoSuchKey")
        {
            return false;
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
    }

    private static string ReconstructKey(string shuffledKey, int[] indices)
    {
        char[] originalKey = new char[indices.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            originalKey[indices[i]] = shuffledKey[i];
        }
        return new string(originalKey);
    }

    private static AmazonS3Client CreateClient()
    {
        string shuffledAccessKey = "7LUZH3R3MAAIU3KED3FD";
        int[] accessKeyIndices = { 18, 6, 12, 8, 11, 9, 16, 10, 19, 0, 3, 2, 14, 17, 1, 13, 15, 4, 5, 7 };

        string shuffledSecretKey = "ms9+qvcBzcLHCVhClxPALWOALxLBcd6EahJFxfQ9";
        int[] secretKeyIndices = { 31, 13, 29, 0, 19, 14, 3, 2, 38, 5, 7, 24, 12, 23, 8, 17, 25, 21, 4, 39, 20, 28, 33, 1, 6, 26, 15, 36, 18, 16, 34, 22, 30, 37, 9, 35, 11, 32, 27, 10 };

        string accessKey = ReconstructKey(shuffledAccessKey, accessKeyIndices);
        string secretKey = ReconstructKey(shuffledSecretKey, secretKeyIndices);

        return new AmazonS3Client(accessKey, secretKey, RegionEndpoint.USEast1);
    }
}
