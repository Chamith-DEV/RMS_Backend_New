-- ============================================================================
-- CUSTOMER_PHONE_CHECK.sql  --  READ-ONLY. Contains only SELECT statements.
-- Run in SSMS against the RMS database and paste the results back.
-- Not part of any project, not committed. Changes no data.
--
-- Purpose: before phones are normalised (all whitespace removed), find
--   1. customers whose phone contains whitespace,
--   2. groups of customers that would COLLIDE once whitespace is removed
--      (the unique index on Customers.Phone would reject the cleanup UPDATE),
--   3. rows that break the new length / email rules (they still load; they only
--      fail validation the next time they are edited).
--
-- Cleanup plan (NOT part of this file, for you to approve):
--   a. For each collision group in query 2, pick the surviving customer.
--   b. UPDATE Orders and Reservations SET CustomerID = <survivor> WHERE CustomerID = <duplicate>.
--   c. Delete the duplicate customer rows.
--   d. UPDATE Customers SET Phone = REPLACE(Phone, ' ', '') (and tabs / CHAR(160) if query 1 shows them).
--   e. Re-run this file; when query 1 returns no rows, remove the REPLACE() transition
--      fallback in CustomerRegistration.FindByPhoneAsync and CustomerService search.
-- ============================================================================

-- 1. Phones that contain whitespace (space, tab, CR, LF, non-breaking space)
SELECT CustomerID, Name, Phone,
       LEN(Phone) AS PhoneLength,
       CASE WHEN Phone LIKE '% %' THEN 1 ELSE 0 END AS HasSpace,
       CASE WHEN Phone LIKE '%' + CHAR(9)   + '%' THEN 1 ELSE 0 END AS HasTab,
       CASE WHEN Phone LIKE '%' + CHAR(160) + '%' THEN 1 ELSE 0 END AS HasNbsp
FROM Customers
WHERE Phone LIKE '% %'
   OR Phone LIKE '%' + CHAR(9)   + '%'
   OR Phone LIKE '%' + CHAR(10)  + '%'
   OR Phone LIKE '%' + CHAR(13)  + '%'
   OR Phone LIKE '%' + CHAR(160) + '%'
ORDER BY Phone;

-- 2. Groups that would collide after normalisation (2 or more customers, same phone once whitespace is removed)
WITH Normalised AS (
    SELECT CustomerID, Name, Phone,
           REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(Phone, ' ', ''), CHAR(9), ''), CHAR(10), ''), CHAR(13), ''), CHAR(160), '') AS NormalisedPhone
    FROM Customers
)
SELECT n.NormalisedPhone,
       n.CustomerID, n.Name, n.Phone,
       (SELECT COUNT(*) FROM Orders       o WHERE o.CustomerID = n.CustomerID) AS Orders,
       (SELECT COUNT(*) FROM Reservations r WHERE r.CustomerID = n.CustomerID) AS Reservations
FROM Normalised n
WHERE n.NormalisedPhone IN (
    SELECT NormalisedPhone FROM Normalised GROUP BY NormalisedPhone HAVING COUNT(*) > 1)
ORDER BY n.NormalisedPhone, n.CustomerID;

-- 3. Rows that break the new rules (counts)
SELECT 'Name longer than 100'   AS [check], COUNT(*) AS [rows] FROM Customers WHERE LEN(Name) > 100
UNION ALL
SELECT 'Phone longer than 30 once whitespace is removed', COUNT(*) FROM Customers
WHERE LEN(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(Phone, ' ', ''), CHAR(9), ''), CHAR(10), ''), CHAR(13), ''), CHAR(160), '')) > 30
UNION ALL
SELECT 'Email longer than 100', COUNT(*) FROM Customers WHERE LEN(Email) > 100
UNION ALL
SELECT 'Email empty string (would become NULL on next edit)', COUNT(*) FROM Customers WHERE Email = ''
UNION ALL
SELECT 'Email present but not like x@y.z', COUNT(*) FROM Customers
WHERE Email IS NOT NULL AND Email <> '' AND Email NOT LIKE '_%@_%._%' ;
