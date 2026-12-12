using Microsoft.EntityFrameworkCore;
using YelG.DAL.Access.Maps.Common;
using YelG.Model.Attendance;
using YelG.Model.Auth;

namespace YelG.DAL.Access.Maps.Main
{
    public class AttendanceRecordMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<AttendanceRecord>(b =>
            {
                b.ToTable("AttendanceRecords");
                b.Property(x => x.PlaceName).HasMaxLength(AttendanceRecord.MaxPlaceName).IsRequired();
                b.Property(x => x.Notes).HasMaxLength(AttendanceRecord.MaxNote).IsRequired();
                b.Property(x => x.CorrectionReason).HasMaxLength(AttendanceRecord.MaxReason);

                b.Ignore(x => x.CheckInLocation);
                b.Ignore(x => x.CheckOutLocation);

                // The day board and the reports read by day; an employee's own log by employee and day.
                b.HasIndex(x => new { x.WorkDay, x.UserId });

                // One open period per employee and day, whatever two phones pressing at once do.
                b.HasIndex(x => new { x.UserId, x.WorkDay })
                    .IsUnique()
                    .HasFilter("[CheckOutAt] IS NULL")
                    .HasDatabaseName("UX_AttendanceRecords_OpenPerDay");

                b.HasOne(x => x.User)
                    .WithMany()
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
                b.HasOne(x => x.Company)
                    .WithMany()
                    .HasForeignKey(x => x.CompanyId)
                    .OnDelete(DeleteBehavior.Restrict);
                b.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(x => x.CorrectedById)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}
