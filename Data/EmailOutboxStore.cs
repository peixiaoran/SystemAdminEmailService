using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace SystemAdminEmailService.Data
{
    /// <summary>EmailOutbox 表的队列读写</summary>
    public class EmailOutboxStore
    {
        private const int MaxErrorMessageLength = 2000;

        private readonly string _connectionString;
        private readonly int _commandTimeout;

        public EmailOutboxStore(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("SystemAdminDb")
                ?? throw new InvalidOperationException("缺少 ConnectionStrings:SystemAdminDb 配置");
            _commandTimeout = configuration.GetValue<int?>("ConnectionStrings:CommandTimeout") ?? 60;
        }

        /// <summary>回收租约已过期的发送中记录，避免进程异常退出后邮件永久卡住</summary>
        public async Task<int> RecoverExpiredAsync(DateTime now, CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = _commandTimeout;
            command.CommandText = """
                UPDATE [Basic].[EmailOutbox]
                SET Status = N'Pending', NextRetryDate = NULL
                WHERE Status = N'Sending' AND (NextRetryDate IS NULL OR NextRetryDate <= @Now);
                """;
            command.Parameters.Add("@Now", System.Data.SqlDbType.DateTime2).Value = now;
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>原子抢占一批待发送邮件并置为发送中，租约到期时间写入 NextRetryDate</summary>
        public async Task<List<EmailOutboxRow>> ClaimBatchAsync(
            int batchSize, DateTime now, DateTime leaseUntil, DateTime minCreatedDate, CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = _commandTimeout;
            command.CommandText = """
                ;WITH Pending AS (
                    SELECT TOP (@BatchSize) *
                    FROM [Basic].[EmailOutbox] WITH (UPDLOCK, READPAST, ROWLOCK)
                    WHERE Status = N'Pending' AND (NextRetryDate IS NULL OR NextRetryDate <= @Now)
                      AND CreatedDate >= @MinCreatedDate
                    ORDER BY CreatedDate, EmailId
                )
                UPDATE Pending
                SET Status = N'Sending', NextRetryDate = @LeaseUntil
                OUTPUT inserted.EmailId, inserted.ToAddress, inserted.CcAddress, inserted.BccAddress,
                       inserted.Subject, inserted.Body, inserted.IsHtml, inserted.Attachments, inserted.RetryCount;
                """;
            command.Parameters.Add("@BatchSize", System.Data.SqlDbType.Int).Value = batchSize;
            command.Parameters.Add("@Now", System.Data.SqlDbType.DateTime2).Value = now;
            command.Parameters.Add("@LeaseUntil", System.Data.SqlDbType.DateTime2).Value = leaseUntil;
            command.Parameters.Add("@MinCreatedDate", System.Data.SqlDbType.DateTime2).Value = minCreatedDate;

            var rows = new List<EmailOutboxRow>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(new EmailOutboxRow
                {
                    EmailId = reader.GetInt64(0),
                    ToAddress = reader.GetString(1),
                    CcAddress = reader.IsDBNull(2) ? null : reader.GetString(2),
                    BccAddress = reader.IsDBNull(3) ? null : reader.GetString(3),
                    Subject = reader.GetString(4),
                    Body = reader.IsDBNull(5) ? null : reader.GetString(5),
                    IsHtml = reader.GetBoolean(6),
                    Attachments = reader.IsDBNull(7) ? null : reader.GetString(7),
                    RetryCount = reader.GetInt32(8)
                });
            }
            return rows;
        }

        /// <summary>标记发送成功</summary>
        public async Task MarkSentAsync(long emailId, DateTime sentDate, CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = _commandTimeout;
            command.CommandText = """
                UPDATE [Basic].[EmailOutbox]
                SET Status = N'Sent', SentDate = @SentDate, ErrorMessage = NULL, NextRetryDate = NULL
                WHERE EmailId = @EmailId;
                """;
            command.Parameters.Add("@EmailId", System.Data.SqlDbType.BigInt).Value = emailId;
            command.Parameters.Add("@SentDate", System.Data.SqlDbType.DateTime2).Value = sentDate;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>标记发送失败：NextRetryDate 非空则重新入队等待重试，为空则记为终态失败</summary>
        public async Task MarkAttemptFailedAsync(
            long emailId, string errorMessage, DateTime? nextRetryDate, CancellationToken cancellationToken)
        {
            if (errorMessage.Length > MaxErrorMessageLength)
                errorMessage = errorMessage[..MaxErrorMessageLength];

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = _commandTimeout;
            command.CommandText = """
                UPDATE [Basic].[EmailOutbox]
                SET Status = CASE WHEN @NextRetryDate IS NULL THEN N'Failed' ELSE N'Pending' END,
                    RetryCount = RetryCount + 1,
                    ErrorMessage = @ErrorMessage,
                    NextRetryDate = @NextRetryDate
                WHERE EmailId = @EmailId;
                """;
            command.Parameters.Add("@EmailId", System.Data.SqlDbType.BigInt).Value = emailId;
            command.Parameters.Add("@ErrorMessage", System.Data.SqlDbType.NVarChar, MaxErrorMessageLength).Value = errorMessage;
            command.Parameters.Add("@NextRetryDate", System.Data.SqlDbType.DateTime2).Value =
                nextRetryDate.HasValue ? nextRetryDate.Value : DBNull.Value;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>释放抢占但未发送的记录，立即重新入队</summary>
        public async Task ReleaseClaimAsync(long emailId, CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = _commandTimeout;
            command.CommandText = """
                UPDATE [Basic].[EmailOutbox]
                SET Status = N'Pending', NextRetryDate = NULL
                WHERE EmailId = @EmailId AND Status = N'Sending';
                """;
            command.Parameters.Add("@EmailId", System.Data.SqlDbType.BigInt).Value = emailId;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
