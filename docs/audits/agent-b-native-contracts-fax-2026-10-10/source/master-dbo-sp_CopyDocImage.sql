
CREATE PROCEDURE [dbo].[sp_CopyDocImage] @КодИзображенияДокумента int, @ТипИзображения char(3), @Server varchar(50), @Path varchar(100), @NetPathFrom varchar(100)
AS
	DECLARE @object int, @hr int, @RetVal varchar(255)
	DECLARE @src varchar(255), @desc varchar(255)

	EXEC @hr = sp_OACreate 'KescoDocs', @object OUT
	IF @hr <> 0
	BEGIN
		EXEC sp_OAGetErrorInfo @object, @src OUT, @desc OUT 
		RAISERROR ('Ошибка при создании объекта KescoDocs: 0x%x, %s, %s',16,1, @hr, @src, @desc)
		RETURN
	END
	
	SET @RetVal  = ''
	EXEC @hr = sp_OAMethod @object, 'CopyDocImage',  @RetVal OUTPUT, @КодИзображенияДокумента, @ТипИзображения, @Server, @Path, @NetPathFrom
	IF @hr <> 0
	BEGIN
		EXEC sp_OAGetErrorInfo @object, @src OUT, @desc OUT 
		RAISERROR('Ошибка копирования изображения документа №%d Источник:%s Описание:%s',16,1, @hr, @src, @desc)		
	END
	ELSE IF @RetVal <> 'OK'
		RAISERROR('Ошибка копирования изображения документа: %d %s',16,1, @КодИзображенияДокумента, @RetVal)
	EXEC @hr = sp_OADestroy @object
