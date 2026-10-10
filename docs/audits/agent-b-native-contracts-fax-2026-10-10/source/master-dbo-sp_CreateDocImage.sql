
CREATE PROCEDURE [dbo].[sp_CreateDocImage] @Server varchar(50), @Path varchar(100), @FileName varchar(300), @КодИзображенияДокумента int, @ТипИзображения char(3), @Размер int OUT, @Изменено datetime OUT
AS
	DECLARE @object int, @hr int, @RetVal varchar(255)
	DECLARE @src varchar(255), @desc varchar(255)

	EXEC @hr = sp_OACreate 'KescoDocs', @object OUT
	IF @hr <> 0
	BEGIN
		EXEC sp_OAGetErrorInfo @object, @src OUT, @desc OUT 
		RAISERROR ('Ошибка при создании объекта KescoDocs: 0x%x, %s, %s',16,1, @hr, @src, @desc)
		RETURN 1
	END
	
	SET @RetVal  = ''
	EXEC @hr = sp_OAMethod @object, 'CreateDocImage',  @RetVal OUT, @Server, @Path, @FileName, @КодИзображенияДокумента, @ТипИзображения
	IF @hr <> 0
	BEGIN
		EXEC sp_OAGetErrorInfo @object, @src OUT, @desc OUT 
		EXEC sp_OADestroy @object
		RAISERROR('Ошибка сохранения изображения документа №%d Источник:%s Описание:%s',16,1, @hr, @src, @desc)		
		RETURN 1
	END
	ELSE IF LEFT(@RetVal,2)<>'OK' OR ISNUMERIC(SUBSTRING(@RetVal, 3, CHARINDEX(' ',@RetVal)-3))=0
		RAISERROR('Ошибка сохранения изображения документа: %s %s',16,1, @FileName, @RetVal)
	ELSE BEGIN
		SET @Размер = SUBSTRING(@RetVal, 3, CHARINDEX(' ',@RetVal)-3)
		SET @src = SUBSTRING(@RetVal,CHARINDEX(' ',@RetVal)+1, 25)
		SET @Изменено = DATEADD(minute,-CONVERT(int,SUBSTRING(@src,22,4)),CONVERT(datetime,SUBSTRING(@src,1,4)+'-'+SUBSTRING(@src,5,2)+'-'+SUBSTRING(@src,7,2)+' '+SUBSTRING(@src,9,2)+':'+SUBSTRING(@src,11,2)+':'+SUBSTRING(@src,13,2),121))
	END
	EXEC @hr = sp_OADestroy @object
	IF @hr <> 0
	BEGIN
		EXEC sp_OAGetErrorInfo @object, @src OUT, @desc OUT 
		RAISERROR ('Ошибка при удалении объекта KescoDocs: 0x%x, %s, %s',16,1, @hr, @src, @desc)
		RETURN 1
	END
	RETURN 0
