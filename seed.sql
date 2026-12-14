-- Sample event so you can test the API. Apply the database migrations before running this script.
INSERT INTO "Events" ("Id","Title","Description","Venue","Category","StartsAt","Capacity")
VALUES (
  '00000000-0000-0000-0000-000000000001',
  'Tech Summit 2027',
  'A one-day conference on cloud, AI and .NET. Parking is available at Gate 2 and costs 50 rupees. Lunch is included. Registration opens at 8 AM and the first talk starts at 9 AM.',
  'Noida Expo Centre',
  'Tech',
  now() + interval '14 days',
  500
) ON CONFLICT ("Id") DO NOTHING;
