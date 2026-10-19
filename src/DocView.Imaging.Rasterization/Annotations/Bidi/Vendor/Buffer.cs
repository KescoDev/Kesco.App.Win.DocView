#nullable disable
#pragma warning disable CS1591
// Adapted for DocView: internal namespace/types; upstream source and changes in README.md.
// RichTextKit
// Copyright © 2019-2020 Topten Software. All Rights Reserved.
// 
// Licensed under the Apache License, Version 2.0 (the "License"); you may 
// not use this product except in compliance with the License. You may obtain 
// a copy of the License at
// 
// http://www.apache.org/licenses/LICENSE-2.0
// 
// Unless required by applicable law or agreed to in writing, software 
// distributed under the License is distributed on an "AS IS" BASIS, WITHOUT 
// WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the 
// License for the specific language governing permissions and limitations 
// under the License.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace DocView.Imaging.Rasterization.BidiVendor.Utils
{
    /// <summary>Расширяемый массив элементов типа T.</summary>
    /// <typeparam name="T">The buffer element type</typeparam>
    [DebuggerDisplay("Length = {Length}")]
    internal class Buffer<T> : IEnumerable<T>, IEnumerable
    {
        /// <summary>Создаёт новый буфер.</summary>
        public Buffer()
        {
            // Создаём начальный массив.
            _data = new T[32];
        }

        /// <summary>Данные, удерживаемые буфером.</summary>
        T[] _data;

        /// <summary>Данные, удерживаемые буфером.</summary>
        public T[] Underlying => _data;

        /// <summary>Используемая длина буфера.</summary>
        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        int _length;

        /// <summary>Возвращает или задаёт длину буфера.</summary>
        /// <remarks>
        /// The internal buffer will be grown if the new length is larger
        /// than the current buffer size.
        /// </remarks>
        public int Length
        {
            get => _length;
            set
            {
                // Теперь увеличиваем буфер.
                if (!GrowBuffer(value))
                {
                    // Если длина растёт, но размер буфера не менялся,
                    // нужно очистить новые элементы.
                    if (value > _length)
                    {
                        Array.Clear(_data, _length, value - _length);
                    }
                }

                // Сохраняем новую длину.
                _length = value;
            }
        }

        /// <summary>Обеспечивает достаточную ёмкость буфера.</summary>
        /// <param name="requiredLength"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool GrowBuffer(int requiredLength)
        {
            if (requiredLength <= _data.Length)
                return false;

            // Вычисляем новую длину.
            int newLength;
            if (_data.Length < 1048576)
            {
                // До 1 МБ увеличиваем вдвое...
                newLength = _data.Length * 2;
            }
            else
            {
                // иначе добавляем по 1 МБ...
                newLength = _data.Length + 1048576;
            }

            // Проверяем достаточность выделяемого объёма.
            if (newLength < requiredLength)
                newLength = requiredLength;

            // Выделяем новый буфер, копируя только _length, а не Data.Length.
            var newData = new T[requiredLength];
            Array.Copy(_data, 0, newData, 0, _length);
            _data = newData;

            return true;
        }

        /// <summary>Очищает буфер, сохраняя внутренний выделенный массив.</summary>
        public void Clear()
        {
            _length = 0;
        }

        /// <summary>Освобождает место вставкой в буфер.</summary>
        /// <param name="position">The position to insert at</param>
        /// <param name="length">The length to insert</param>
        /// <param name="clear">Whether to clear the inserted part of the buffer</param>
        /// <returns>The new buffer area as a slice</returns>
        public Slice<T> Insert(int position, int length, bool clear = true)
        {
            // Нужно ли увеличить внутренний буфер?
            GrowBuffer(_length + length);

            // Сдвигаем существующие данные, освобождая место для вставки.
            if (position < _length)
            {
                Array.Copy(_data, position, _data, position + length, _length - position);
            }

            // Обновляем длину.
            _length += length;

            // Нужно ли очистить?
            if (clear)
                Array.Clear(_data, position, length);

            // Возвращаем срез.
            return SubSlice(position, length);
        }

        /// <summary>Вставляет срез данных в буфер.</summary>
        /// <param name="position">The position to insert at</param>
        /// <param name="data">The data to insert</param>
        /// <returns>The newly inserted data as a slice</returns>
        public Slice<T> Insert(int position, Slice<T> data)
        {
            // Освобождаем место.
            var slice = Insert(position, data.Length, false);

            // Копируем исходный срез.
            Array.Copy(data.Underlying, data.Start, _data, position, data.Length);

            // Возвращаем срез.
            return slice;
        }

        /// <summary>Добавляет место в буфер, возвращая срез запрошенного размера.</summary>
        /// <param name="length">Number of elements to add</param>
        /// <param name="clear">True to clear the content; otherwise false</param>
        /// <returns>A slice representing the allocated elements.</returns>
        public Slice<T> Add(int length, bool clear = true)
        {
            return Insert(_length, length, clear);
        }

        /// <summary>Добавляет срез данных в буфер.</summary>
        /// <param name="slice">The slice to be added</param>
        /// <returns>A slice representing the added elements.</returns>
        public Slice<T> Add(Slice<T> slice)
        {
            var pos = _length;

            // Нужно ли увеличить внутренний буфер?
            GrowBuffer(_length + slice.Length);
            _length += slice.Length;

            // Копируем срез.
            Array.Copy(slice.Underlying, slice.Start, _data, pos, slice.Length);

            // Возвращаем позицию.
            return SubSlice(pos, slice.Length);
        }

        /// <summary>Удаляет участок буфера.</summary>
        /// <param name="from">The position to delete from</param>
        /// <param name="length">The length to of the deletion</param>
        public void Delete(int from, int length)
        {
            // Ограничиваем размером буфера.
            if (from >= _length)
                return;
            if (from + length >= _length)
                length = _length - from;

            // Сдвигаем оставшиеся данные.
            if (from + length < _length)
            {
                Array.Copy(_data, from + length, _data, from, _length - (from + length));
            }

            // Обновляем длину.
            _length -= length;
        }

        /// <summary>Возвращает ссылку на элемент буфера.</summary>
        /// <param name="index">The element index</param>
        /// <returns>A reference to the element value.</returns>
        public ref T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (index < 0 || index >= _length)
                    throw new ArgumentOutOfRangeException(nameof(index));
                return ref _data[index];
            }
        }

        /// <summary>Возвращает диапазон буфера как <see cref="Slice{T}"/>.</summary>
        /// <param name="start">Start offset of the slice</param>
        /// <param name="length">Length of the slice</param>
        /// <returns>A slice for the specified sub-range</returns>
        public Slice<T> SubSlice(int start, int length)
        {
            if (start < 0 || start + length > _length)
            {
                throw new ArgumentOutOfRangeException($"Invalid buffer slice range ({start},{length}) with buffer length of {_length}");
            }

            return new Slice<T>(_data, start, length);
        }

        /// <summary>Возвращает всё содержимое буфера как <see cref="Slice{T}"/>.</summary>
        /// <returns>A Slice</returns>
        public Slice<T> AsSlice()
        {
            return SubSlice(0, _length);
        }

        /// <summary>Разбивает буфер UTF-32 по типу кодовой точки.</summary>
        /// <param name="delim">The delimiter</param>
        /// <returns>An enumeration of slices</returns>
        public IEnumerable<Slice<T>> Split(T delim)
        {
            int start = 0;
            for (int i = 0; i < Length; i++)
            {
                if (_data[i].Equals(delim))
                {
                    yield return SubSlice(start, i - start);
                    start = i + 1;
                }
            }
            yield return SubSlice(start, Length - start);
        }

        /// <summary>Разбивает буфер UTF-32 по типу кодовой точки.</summary>
        /// <param name="delim">The delimiter to split on</param>
        /// <returns>An enumeration of offset/length for each range</returns>
        public IEnumerable<(int Offset, int Length)> GetRanges(T delim)
        {
            int start = 0;
            for (int i = 0; i < Length; i++)
            {
                if (_data[i].Equals(delim))
                {
                    yield return (start, i - start);
                    start = i + 1;
                }
            }
            yield return (start, Length - start);
        }

        /// <summary>Заменяет все вхождения значения в буфере другим значением.</summary>
        /// <param name="oldValue">The value to replace</param>
        /// <param name="newValue">The new value</param>
        /// <returns>The number of replacements made</returns>
        public int Replace(T oldValue, T newValue)
        {
            int count = 0;
            for (int i = 0; i < Length; i++)
            {
                if (_data[i].Equals(oldValue))
                {
                    _data[i] = newValue;
                    count++;
                }
            }
            return count;
        }

        IEnumerator<T> IEnumerable<T>.GetEnumerator()
        {
            return new ArraySliceEnumerator<T>(_data, 0, _length);
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return new ArraySliceEnumerator<T>(_data, 0, _length);
        }
    }
}
