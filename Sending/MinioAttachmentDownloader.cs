using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using SystemAdminEmailService.Options;

namespace SystemAdminEmailService.Sending
{
    /// <summary>从 Minio 下载邮件附件到本地临时文件</summary>
    public class MinioAttachmentDownloader
    {
        private readonly IMinioClient _client;
        private readonly MinioSettings _settings;

        public MinioAttachmentDownloader(IOptions<MinioSettings> settings)
        {
            _settings = settings.Value;
            var client = new MinioClient()
                .WithEndpoint(_settings.Endpoint)
                .WithCredentials(_settings.AccessKey, _settings.SecretKey);
            if (_settings.UseSSL)
                client = client.WithSSL();
            _client = client.Build();
        }

        public async Task DownloadAsync(string objectName, string localFilePath, CancellationToken cancellationToken)
        {
            // MinioService.UploadFile 返回的路径带前导 /，实际对象 Key 不带
            objectName = objectName.TrimStart('/');
            await _client.GetObjectAsync(new GetObjectArgs()
                .WithBucket(_settings.DefaultBucket)
                .WithObject(objectName)
                .WithFile(localFilePath), cancellationToken);
        }
    }
}
