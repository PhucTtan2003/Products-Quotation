namespace BaoGia.Employee.Models
{
    using System.Collections.Generic;
    using BaoGia.Quote.Models;   // để dùng QuoteScheduler và Notification

    public class EmployeeHomeVm
    {
        public string UserName { get; set; } = "";
        public string Role { get; set; } = "";
        public List<QuoteScheduler> MySchedules { get; set; } = new();
        public List<Notification> RecentNotifications { get; set; } = new();
    }
}
