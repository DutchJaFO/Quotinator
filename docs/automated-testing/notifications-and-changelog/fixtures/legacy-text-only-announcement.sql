DELETE FROM System_NotificationTranslation WHERE NotificationId IN
  (SELECT Id FROM System_Notification WHERE MetadataKind = 'Announcement');
DELETE FROM System_Notification WHERE MetadataKind = 'Announcement';
INSERT INTO System_Notification (Id, Type, Title, Body, Metadata, MetadataKind, ExpiresAt, IsDismissed, DateCreated, IsDeleted) VALUES
  ('a0000312-0000-4000-8000-000000000001','Information','Legacy text-matched row','Two API operation IDs were renamed, including GetAllImportBatches.',NULL,NULL,NULL,0,'2026-01-01 00:00:00',0);
