using System;
using System.Collections.Generic;
using System.Text;

namespace Ledger.EventConsumer
{
    public class RabbitMqOptions
    {
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Queue { get; set; } = string.Empty;

        public string RetryQueue { get; set; } = string.Empty;

        public string DeadLetterQueue { get; set; } = string.Empty;

        public int RetryDelayMilliseconds { get; set; } = 5000;

        public int MaxRetryAttempts { get; set; } = 5;
    }
}
