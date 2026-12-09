/*
   POINT7VEN local demo-data seed for Station 01.
   Synthetic stock, supplier receipt, and dip rows are explicitly marked DEMO.
   Replace them with physical measurements and supplier documents before live operation.
   Safe to rerun: existing products, users, sales, shifts, tank records, and legal BIR details are preserved.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;

DECLARE @BranchId int = 1;
DECLARE @ActorId int = 1;
DECLARE @Now datetime2 = SYSUTCDATETIME();
DECLARE @SupplierId int;
DECLARE @ReceiptId int;
DECLARE @ReceiptTankId int;
DECLARE @ReceiptMovementId bigint;
DECLARE @StationShiftId int;
DECLARE @PreviousStationShiftId int;
DECLARE @MappingsChanged int = 0;
DECLARE @ReceiptReference nvarchar(80) = N'DEMO-PETRON-RECEIPT-001';
DECLARE @ReceiptMovementRef nvarchar(120) = N'DEMO-RECEIPT:DEMO-PETRON-RECEIPT-001';
DECLARE @DemoReason nvarchar(500) = N'DEMO DATA ONLY: sample fuel quantity for local walkthrough. Replace with a verified physical dip and supplier paperwork before live operation.';
DECLARE @DemoDipNote nvarchar(500) = N'DEMO DATA ONLY: sample tank dip matching the seeded ledger. Replace with an actual measured tank dip before live operation.';

IF DB_NAME() <> N'GasPos' THROW 51000, 'This seed is restricted to the local GasPos database.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.Branches WHERE Id = @BranchId)
    THROW 51001, 'Expected demo station Station 01 (branch 1) was not found.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.Associates WHERE Id = @ActorId AND BranchId = @BranchId AND IsActive = 1)
    THROW 51002, 'The expected active local administrator was not found.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    /* Add one supplier record; no real supplier tax ID is invented. */
    SELECT @SupplierId = Id
    FROM dbo.FuelSuppliers
    WHERE BranchId = @BranchId AND Name = N'Petron Demo Supplier';

    IF @SupplierId IS NULL
    BEGIN
        INSERT dbo.FuelSuppliers (BranchId, Name, Tin, Active)
        VALUES (@BranchId, N'Petron Demo Supplier', NULL, 1);
        SET @SupplierId = CONVERT(int, SCOPE_IDENTITY());
    END;

    /* Create one active tank for any active fuel grade that does not already have one. */
    INSERT dbo.FuelTanks (BranchId, GradeId, Name, Code, CapacityLiters, VarianceToleranceLiters, Active)
    SELECT @BranchId, g.Id,
        CONCAT(g.Name, N' tank (demo)'),
        CASE g.Code
            WHEN N'XCS' THEN N'XCS-01'
            WHEN N'XTRA-ADVANCE' THEN N'XTRA-ADVANCE-01'
            WHEN N'BLAZE-100' THEN N'BLAZE-100-01'
            WHEN N'DIESEL-MAX' THEN N'DIESEL-MAX-01'
            WHEN N'TURBO-DIESEL' THEN N'TURBO-DIESEL-01'
            ELSE LEFT(CONCAT(N'DEMO-', UPPER(g.Code)), 24)
        END,
        15000.000, 0.000, 1
    FROM dbo.FuelGrades g
    WHERE g.BranchId = @BranchId AND g.Active = 1
      AND NOT EXISTS (SELECT 1 FROM dbo.FuelTanks t WHERE t.BranchId = @BranchId AND t.GradeId = g.Id AND t.Active = 1);

    /* Map only unmapped or invalid nozzles; keep valid existing mappings. */
    UPDATE p
    SET TankId = t.Id
    FROM dbo.FuelPositions p
    CROSS APPLY (
        SELECT TOP (1) candidate.Id
        FROM dbo.FuelTanks candidate
        WHERE candidate.BranchId = @BranchId AND candidate.GradeId = p.GradeId AND candidate.Active = 1
        ORDER BY candidate.Id
    ) t
    WHERE p.BranchId = @BranchId AND p.Active = 1
      AND (p.TankId IS NULL OR NOT EXISTS (
          SELECT 1 FROM dbo.FuelTanks currentTank
          WHERE currentTank.Id = p.TankId AND currentTank.BranchId = @BranchId
            AND currentTank.GradeId = p.GradeId AND currentTank.Active = 1));
    SET @MappingsChanged = @@ROWCOUNT;

    /* Add clearly marked opening stock to mapped tanks that do not yet have an opening movement. */
    INSERT dbo.FuelMovements
        (ClientRef, BranchId, TankId, StationShiftId, PositionId, FuelDeliveryId, RelatedMovementId, ControllerEventId,
         CreatedById, ApprovedById, Kind, QuantityLiters, Reason, SourceRef, OccurredAt, CreatedAt)
    SELECT NEWID(), @BranchId, t.Id, NULL, NULL, NULL, NULL, NULL,
        @ActorId, @ActorId, 0,
        CASE g.Code
            WHEN N'XCS' THEN 6000.000
            WHEN N'XTRA-ADVANCE' THEN 5000.000
            WHEN N'BLAZE-100' THEN 10.000
            WHEN N'DIESEL-MAX' THEN 8000.000
            WHEN N'TURBO-DIESEL' THEN 6500.000
            ELSE 3000.000
        END,
        @DemoReason,
        CONCAT(N'DEMO-SEED-OPENING:', g.Code), @Now, @Now
    FROM dbo.FuelTanks t
    JOIN dbo.FuelGrades g ON g.Id = t.GradeId AND g.BranchId = @BranchId
    WHERE t.BranchId = @BranchId AND t.Active = 1
      AND EXISTS (SELECT 1 FROM dbo.FuelPositions p WHERE p.BranchId = @BranchId AND p.Active = 1 AND p.TankId = t.Id)
      AND NOT EXISTS (SELECT 1 FROM dbo.FuelMovements m WHERE m.TankId = t.Id AND m.Kind = 0);

    /* A demo receipt makes the receiving flow visible and brings the existing Blaze tank to 5,000 L. */
    SELECT @ReceiptTankId = t.Id
    FROM dbo.FuelTanks t
    JOIN dbo.FuelGrades g ON g.Id = t.GradeId
    WHERE t.BranchId = @BranchId AND t.Active = 1 AND g.Code = N'BLAZE-100';

    IF @ReceiptTankId IS NULL THROW 51003, 'A demo Blaze 100 tank could not be resolved.', 1;

    SELECT @ReceiptId = Id FROM dbo.FuelReceipts WHERE BranchId = @BranchId AND Reference = @ReceiptReference;
    IF @ReceiptId IS NULL
    BEGIN
        INSERT dbo.FuelReceipts
            (ClientRef, BranchId, StationShiftId, SupplierId, TankId, Reference, InvoicedLiters, VerifiedLiters,
             DifferenceLiters, Status, CreatedById, ApprovedById, ReceivedAt, CreatedAt, ApprovedAt, MovementId, Notes)
        VALUES
            ('90000000-0000-4000-8000-000000000001', @BranchId, NULL, @SupplierId, @ReceiptTankId,
             @ReceiptReference, 4990.000, 4990.000, 0.000, 1, @ActorId, @ActorId,
             @Now, @Now, @Now, NULL,
             N'DEMO DATA ONLY: sample approved receipt for local walkthrough; not a supplier invoice.');
        SET @ReceiptId = CONVERT(int, SCOPE_IDENTITY());
    END;

    SELECT @ReceiptMovementId = Id FROM dbo.FuelMovements WHERE BranchId = @BranchId AND SourceRef = @ReceiptMovementRef;
    IF @ReceiptMovementId IS NULL
    BEGIN
        INSERT dbo.FuelMovements
            (ClientRef, BranchId, TankId, StationShiftId, PositionId, FuelDeliveryId, RelatedMovementId, ControllerEventId,
             CreatedById, ApprovedById, Kind, QuantityLiters, Reason, SourceRef, OccurredAt, CreatedAt)
        VALUES
            ('90000000-0000-4000-8000-000000000002', @BranchId, @ReceiptTankId, NULL, NULL, NULL, NULL, NULL,
             @ActorId, @ActorId, 1, 4990.000,
             N'DEMO DATA ONLY: sample supplier receipt; not an actual delivery.',
             @ReceiptMovementRef, @Now, @Now);
        SET @ReceiptMovementId = CONVERT(bigint, SCOPE_IDENTITY());
    END;
    UPDATE dbo.FuelReceipts SET MovementId = @ReceiptMovementId WHERE Id = @ReceiptId AND MovementId IS NULL;

    /* Establish one sample price-history baseline for each active grade that has no history yet. */
    INSERT dbo.FuelPriceHistories (BranchId, GradeId, PricePerLiter, EffectiveAt, ChangedById, Reason)
    SELECT @BranchId, g.Id, g.PricePerLiter, @Now, @ActorId, N'Demo baseline copied from the configured station price.'
    FROM dbo.FuelGrades g
    WHERE g.BranchId = @BranchId AND g.Active = 1
      AND NOT EXISTS (SELECT 1 FROM dbo.FuelPriceHistories h WHERE h.BranchId = @BranchId AND h.GradeId = g.Id);

    /* Record an explicitly marked sample dip at current book stock for each mapped tank. */
    ;WITH TankBalances AS (
        SELECT t.Id AS TankId, t.GradeId, COALESCE(SUM(m.QuantityLiters), 0.000) AS BookLiters
        FROM dbo.FuelTanks t
        LEFT JOIN dbo.FuelMovements m ON m.TankId = t.Id AND m.BranchId = @BranchId
        WHERE t.BranchId = @BranchId AND t.Active = 1
          AND EXISTS (SELECT 1 FROM dbo.FuelPositions p WHERE p.BranchId = @BranchId AND p.Active = 1 AND p.TankId = t.Id)
        GROUP BY t.Id, t.GradeId
    )
    INSERT dbo.FuelTankMeasurements
        (ClientRef, BranchId, TankId, StationShiftId, Source, ObservedLiters, RawLevel, RawUnit,
         ResolutionLiters, MeasuredAt, ReceivedAt, RecordedById, ControllerEventKey, Notes)
    SELECT NEWID(), @BranchId, b.TankId, NULL, 0, b.BookLiters, NULL, NULL,
        0.001, @Now, @Now, @ActorId, NULL, @DemoDipNote
    FROM TankBalances b
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.FuelTankMeasurements existing
        WHERE existing.BranchId = @BranchId AND existing.TankId = b.TankId AND existing.Notes = @DemoDipNote
    );

    /* Start a usable demo station shift, carrying forward the prior close readings exactly. */
    SELECT TOP (1) @StationShiftId = Id
    FROM dbo.StationShifts
    WHERE BranchId = @BranchId AND Status = 0 AND LegacyShiftId IS NULL
    ORDER BY OpenedAt DESC;

    IF @StationShiftId IS NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM dbo.FuelPositions WHERE BranchId = @BranchId AND Active = 1)
            THROW 51004, 'Add at least one active nozzle before seeding a station shift.', 1;
        IF EXISTS (
            SELECT 1 FROM dbo.FuelPositions p
            LEFT JOIN dbo.FuelTanks t ON t.Id = p.TankId AND t.BranchId = @BranchId AND t.Active = 1 AND t.GradeId = p.GradeId
            WHERE p.BranchId = @BranchId AND p.Active = 1 AND t.Id IS NULL
        ) THROW 51005, 'Every active nozzle must map to an active same-grade tank.', 1;
        IF EXISTS (
            SELECT 1 FROM dbo.FuelPositions p
            WHERE p.BranchId = @BranchId AND p.Active = 1
              AND NOT EXISTS (SELECT 1 FROM dbo.FuelMovements m WHERE m.TankId = p.TankId AND m.Kind = 0)
        ) THROW 51006, 'Every mapped tank needs an opening balance before the shift can open.', 1;

        SELECT TOP (1) @PreviousStationShiftId = Id
        FROM dbo.StationShifts
        WHERE BranchId = @BranchId AND Status = 1
        ORDER BY ClosedAt DESC;
        IF @PreviousStationShiftId IS NULL
            THROW 51007, 'A prior closing shift is needed to carry the demo nozzle meters forward.', 1;
        IF EXISTS (
            SELECT 1 FROM dbo.FuelPositions p
            WHERE p.BranchId = @BranchId AND p.Active = 1
              AND NOT EXISTS (SELECT 1 FROM dbo.StationShiftNozzleMeters m
                  WHERE m.StationShiftId = @PreviousStationShiftId AND m.PositionId = p.Id AND m.Closing IS NOT NULL)
        ) THROW 51008, 'A prior closing meter reading is missing for an active nozzle.', 1;

        INSERT dbo.StationShifts (BranchId, OpenedById, ClosedById, ApprovedById, OpenedAt, ClosedAt,
            Status, PreviousStationShiftId, LegacyShiftId, ClosingReason, OutstandingFuelJson, ClosingSnapshotJson)
        VALUES (@BranchId, @ActorId, NULL, NULL, @Now, NULL, 0, @PreviousStationShiftId, NULL, NULL, NULL, NULL);
        SET @StationShiftId = CONVERT(int, SCOPE_IDENTITY());

        INSERT dbo.StationShiftNozzleMeters
            (StationShiftId, PositionId, PositionLabel, Opening, Closing, RecordedLiters, VarianceLiters,
             ReadingResolution, ControllerOpening, ControllerClosing)
        SELECT @StationShiftId, p.Id, p.Label, previousMeter.Closing, NULL, 0, 0, 0.001, NULL, NULL
        FROM dbo.FuelPositions p
        JOIN dbo.StationShiftNozzleMeters previousMeter
          ON previousMeter.StationShiftId = @PreviousStationShiftId AND previousMeter.PositionId = p.Id
        WHERE p.BranchId = @BranchId AND p.Active = 1;

        INSERT dbo.AuditEvents (ActorAssociateId, CreatedAt, Action, EntityType, EntityId, NewValuesJson, Reason)
        SELECT @ActorId, @Now, N'StationShiftOpened', N'StationShift', CONVERT(nvarchar(100), @StationShiftId),
            NULL,
            CONCAT(N'DEMO DATA ONLY: local walkthrough shift carried forward from station shift ',
                @PreviousStationShiftId, N'; replace sample tank levels with physical dips before live operation.');
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.AuditEvents WHERE Action = N'FuelStationDemoDataSeeded' AND EntityType = N'DemoSeed' AND EntityId = CONVERT(nvarchar(100), @BranchId))
    BEGIN
        INSERT dbo.AuditEvents (ActorAssociateId, CreatedAt, Action, EntityType, EntityId, NewValuesJson, Reason)
        VALUES (@ActorId, @Now, N'FuelStationDemoDataSeeded', N'DemoSeed', CONVERT(nvarchar(100), @BranchId), NULL,
            N'Local Petron-style demo seed. Synthetic quantities and receipt are not valid operating records.');
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

SELECT 'DEMO_SEED_RESULT' AS Result,
    @StationShiftId AS OpenStationShiftId,
    (SELECT COUNT(*) FROM dbo.FuelPositions WHERE BranchId = @BranchId AND Active = 1 AND TankId IS NOT NULL) AS MappedActiveNozzles,
    (SELECT COUNT(*) FROM dbo.FuelTanks WHERE BranchId = @BranchId AND Active = 1) AS ActiveTanks,
    (SELECT COUNT(*) FROM dbo.FuelSuppliers WHERE BranchId = @BranchId AND Active = 1) AS ActiveSuppliers,
    (SELECT COUNT(*) FROM dbo.FuelReceipts WHERE BranchId = @BranchId) AS FuelReceipts,
    (SELECT COUNT(*) FROM dbo.FuelPriceHistories WHERE BranchId = @BranchId) AS FuelPriceHistoryRows,
    (SELECT COUNT(*) FROM dbo.Shifts WHERE BranchId = @BranchId AND Status = 0) AS OpenTillSessions;

SELECT 'TANK_STOCK' AS Result, t.Id, t.Code, t.Name, g.Name AS FuelGrade, t.CapacityLiters,
    COALESCE(SUM(m.QuantityLiters), 0.000) AS BookLiters,
    (SELECT TOP (1) tm.ObservedLiters FROM dbo.FuelTankMeasurements tm
     WHERE tm.BranchId = @BranchId AND tm.TankId = t.Id ORDER BY tm.MeasuredAt DESC, tm.Id DESC) AS LastMeasuredLiters
FROM dbo.FuelTanks t
JOIN dbo.FuelGrades g ON g.Id = t.GradeId
LEFT JOIN dbo.FuelMovements m ON m.TankId = t.Id AND m.BranchId = @BranchId
WHERE t.BranchId = @BranchId AND t.Active = 1
GROUP BY t.Id, t.Code, t.Name, g.Name, t.CapacityLiters
ORDER BY g.Name;
