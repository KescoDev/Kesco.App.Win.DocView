
CREATE PROCEDURE [dbo].[sp_Delete_Документ] @КодДокументаУдаляемого int, @КодДокументаЗамещающего int, @Выполнить int = 0
AS
	SET NOCOUNT ON
	DECLARE @КодИзображенияДокументаОсновного int
	DECLARE @Send cursor, @ip varchar(15), @port int, @messtr varchar(100), @КодИзображенияДокументаОсновного_OLD int, @Описание_Old nvarchar(500)

	IF NOT EXISTS(SELECT * FROM Документы.dbo.vwКодыДокументов WHERE КодДокумента = @КодДокументаУдаляемого)
	BEGIN
		RAISERROR('Нет доступа к удаляемому документу', 16, 1)
		RETURN
	END
	IF EXISTS(SELECT * FROM Документы.dbo.ПодписиДокументов WHERE КодДокумента = @КодДокументаУдаляемого)
	BEGIN
		RAISERROR('Документ не может быть удален, т.к. он подписан', 12, 1)
		RETURN
	END
	IF @КодДокументаЗамещающего <> -1
	BEGIN
		IF @КодДокументаУдаляемого = @КодДокументаЗамещающего
		BEGIN
			RAISERROR('Удаляемый и замещающий документы должны быть различны',16,1)		
			RETURN
		END
		IF NOT EXISTS(SELECT * FROM Документы.dbo.vwКодыДокументов WHERE КодДокумента = @КодДокументаЗамещающего)
		BEGIN
			RAISERROR('Нет доступа к замещающему документу',16,1)		
			RETURN
		END
		DECLARE @RV int
		EXEC @RV = Документы.dbo.sp_ПроверкаСвязейСливаемыхДокументов @КодДокументаЗамещающего, @КодДокументаУдаляемого
		IF @RV = 1
		BEGIN
			RAISERROR('Слияние документов невозможно, так как имеются другие документы, которые одновременно являются основанием для одного сливаемого документа и вытекающими из другого сливаемого документа',12,1)		
			RETURN
		END
		BEGIN TRANSACTION
		DELETE Документы.dbo.vwСвязиДокументовПорядок WHERE КодСвязиДокументов IN (
			SELECT	КодСвязиДокументов FROM Документы.dbo.vwСвязиДокументов 
			WHERE	КодДокументаОснования = @КодДокументаУдаляемого AND КодДокументаВытекающего = @КодДокументаЗамещающего UNION
			SELECT	КодСвязиДокументов FROM Документы.dbo.vwСвязиДокументов 
			WHERE	КодДокументаОснования = @КодДокументаЗамещающего AND КодДокументаВытекающего = @КодДокументаУдаляемого )

		IF EXISTS(SELECT * FROM Документы.dbo.vwДокументыДанные WHERE КодДокумента = @КодДокументаУдаляемого) AND
		   (
			EXISTS(SELECT * FROM Документы.dbo.vwДокументыДанные WHERE КодДокумента = @КодДокументаЗамещающего) OR
			(SELECT КодТипаДокумента FROM Документы.dbo.vwДокументы WHERE КодДокумента = @КодДокументаЗамещающего) <>
			(SELECT КодТипаДокумента FROM Документы.dbo.vwДокументы WHERE КодДокумента = @КодДокументаУдаляемого)
		   )
		DELETE Документы.dbo.vwДокументыДанные WHERE КодДокумента = @КодДокументаУдаляемого

		IF (SELECT КодИзображенияДокументаОсновного FROM Документы.dbo.vwДокументы WHERE КодДокумента = @КодДокументаЗамещающего) IS NULL
			(SELECT @КодИзображенияДокументаОсновного = КодИзображенияДокументаОсновного FROM Документы.dbo.vwДокументы WHERE КодДокумента = @КодДокументаУдаляемого)

/*		UPDATE Документы.dbo.vwДокументы 
		SET КодИзображенияДокументаОсновного = CASE WHEN  КодИзображенияДокументаОсновного IS NULL THEN
			(SELECT КодИзображенияДокументаОсновного FROM Документы.dbo.vwДокументы WHERE КодДокумента = @КодДокументаУдаляемого)
			ELSE КодИзображенияДокументаОсновного END
		WHERE КодДокумента = @КодДокументаЗамещающего
*/
		SELECT @КодИзображенияДокументаОсновного_OLD = КодИзображенияДокументаОсновного, @Описание_Old = Описание FROM Документы.dbo.vwДокументы WHERE КодДокумента = @КодДокументаЗамещающего
	END
	ELSE 
	BEGIN
--Изменения Никифоров
		IF EXISTS(SELECT * FROM Документы.dbo.vwИзображенияДокументов WHERE КодДокумента = @КодДокументаУдаляемого AND КодПечатнойФормы IS NULL)
			AND NOT EXISTS(SELECT * FROM Инвентаризация.dbo.fn_ТекущиеРоли() WHERE КодРоли = 20)
		BEGIN
			RAISERROR('Нет прав для удаления документа с изображениями.', 12, 1)		
			RETURN
		END

		IF EXISTS(SELECT * FROM Документы.dbo.vwИзображенияДокументовlog WHERE КодДокумента = @КодДокументаУдаляемого AND Direction = 2)
		BEGIN
			RAISERROR('Документ не может быть удалён, т.к. содержит изображения, отправлявшиеся по факсу или Е-mail', 12, 1)
			RETURN
		END

		BEGIN TRANSACTION
	END

	DECLARE @Filter varchar(50)
	SELECT @Filter = '#' + CONVERT(varchar, КодТипаДокумента) + '#' FROM Документы.dbo.vwДокументы WHERE КодДокумента = @КодДокументаУдаляемого

	EXEC sp_Delete 'localhost', 'Документы', 'Документы', @КодДокументаУдаляемого, @КодДокументаЗамещающего, @Выполнить, @Filter
	IF @@ERROR <> 0 
	BEGIN
		ROLLBACK TRANSACTION
		RETURN
	END

	IF @КодИзображенияДокументаОсновного IS NOT NULL
		UPDATE Документы.dbo.vwДокументы SET КодИзображенияДокументаОсновного = @КодИзображенияДокументаОсновного WHERE КодДокумента = @КодДокументаЗамещающего

	COMMIT TRANSACTION

	IF @КодДокументаЗамещающего <> -1
	IF EXISTS(SELECT * FROM Документы.dbo.vwДокументы WHERE КодДокумента = @КодДокументаЗамещающего
		AND КодИзображенияДокументаОсновного = @КодИзображенияДокументаОсновного_OLD AND Описание = @Описание_Old)
	BEGIN		
		UPDATE Документы.dbo.РегистрацияРассылки SET Надёжность = Надёжность - 1 WHERE КодУсловия = 14 AND КодПараметра = @КодДокументаЗамещающего
		IF @@ROWCOUNT > 0
		BEGIN
			SET @Send = CURSOR FOR SELECT IPАдрес, Порт FROM Документы.dbo.РегистрацияРассылки WHERE КодУсловия = 14 AND КодПараметра = @КодДокументаЗамещающего
			OPEN @Send
			FETCH NEXT FROM @Send INTO @ip, @port
			WHILE @@FETCH_STATUS = 0
			BEGIN
				SET @messtr = '14|' + CONVERT(varchar, @КодДокументаЗамещающего) + 'D'
				EXEC master.dbo.xp_SendIpMessage @ip, @port, @messtr
				FETCH NEXT FROM @Send INTO @ip, @port
			END
			CLOSE @Send DEALLOCATE @Send
		END
		DELETE FROM Документы.dbo.РегистрацияРассылки WHERE КодУсловия = 14 AND Надёжность = 0
	END
	

/*
	IF @КодДокументаЗамещающего = -1 AND @Выполнить = 1
	BEGIN
		DECLARE	@КодИзображенияДокумента int, @CURS CURSOR
	
		SET @CURS = CURSOR FOR SELECT КодИзображенияДокумента FROM Документы.dbo.vwИзображенияДокументов WHERE КодДокумента = @КодДокументаУдаляемого
		OPEN @CURS
		FETCH NEXT FROM @CURS INTO @КодИзображенияДокумента
		WHILE @@FETCH_STATUS = 0
		BEGIN	
			EXEC dbo.sp_DeleteDocImage @КодИзображенияДокумента
			FETCH NEXT FROM @CURS INTO @КодИзображенияДокумента
		END
		CLOSE @CURS DEALLOCATE @CURS
	END
*/
