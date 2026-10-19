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
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using DocView.Imaging.Rasterization.BidiVendor.Utils;

namespace DocView.Imaging.Rasterization.BidiVendor
{
    /// <summary>Реализация двунаправленного алгоритма Unicode UAX #9: https://unicode.org/reports/tr9/.</summary>
    /// <remarks>
    /// The Bidi algorithm uses a number of memory arrays for resolved 
    /// types, level information, bracket types, x9 removal maps and 
    /// more...
    /// 
    /// This implementation of the Bidi algorithm has been designed
    /// to reduce memory pressure on the GC by re-using the same 
    /// work buffers, so instances of this class should be re-used
    /// as much as possible.
    /// </remarks>
    class Bidi
    {
        /// <summary>Создаёт новый обработчик алгоритма Bidi.</summary>
        public Bidi()
        {
        }

        /// <summary>Возвращает определённые уровни.</summary>
        public Slice<sbyte> ResolvedLevels => _resolvedLevels;

        /// <summary>Возвращает определённый уровень вложенности абзаца.</summary>
        public int ResolvedParagraphEmbeddingLevel => _paragraphEmbeddingLevel;

        /// <summary>Обрабатывает данные Bidi.</summary>
        public void Process(
            Slice<Directionality> types,
            Slice<PairedBracketType> pairedBracketTypes,
            Slice<int> pairedBracketValues,
            sbyte paragraphEmbeddingLevel,
            bool? hasBrackets,
            bool? hasEmbeddings,
            bool? hasIsolates,
            Slice<sbyte>? outLevels
            )
        {
            // Сброс состояния
            _isolatePairs.Clear();
            _workingTypesBuffer.Clear();
            _levelRuns.Clear();
            _resolvedLevelsBuffer.Clear();

            // Подготовка исходных и рабочих типов
            _originalTypes = types;
            _workingTypes = _workingTypesBuffer.Add(types);

            // Фиксация значений и типов парных скобок
            _pairedBracketTypes = pairedBracketTypes;
            _pairedBracketValues = pairedBracketValues;

            // Сохранение известных сведений
            _hasBrackets = hasBrackets ?? _pairedBracketTypes.Length == _originalTypes.Length;
            _hasEmbeddings = hasEmbeddings ?? true;
            _hasIsolates = hasIsolates ?? true;

            // Поиск всех пар изоляторов
            FindIsolatePairs();

            // Определение уровня вложенности абзаца
            if (paragraphEmbeddingLevel == 2)
                _paragraphEmbeddingLevel = ResolveEmbeddingLevel(_originalTypes);
            else
                _paragraphEmbeddingLevel = paragraphEmbeddingLevel;

            // Создание буфера определённых уровней
            if (outLevels.HasValue)
            {
                if (outLevels.Value.Length != _originalTypes.Length)
                    throw new ArgumentException("Out levels must be the same length as the input data");
                _resolvedLevels = outLevels.Value;
            }
            else
            {
                _resolvedLevels = _resolvedLevelsBuffer.Add(_originalTypes.Length);
                _resolvedLevels.Fill(_paragraphEmbeddingLevel);
            }

            // Определение явных уровней вложенности (правила X1-X8)
            ResolveExplicitEmbeddingLevels();

            // Построение отображения по правилу X9
            BuildX9RemovalMap();

            // Обработка всех изолированных последовательностей участков
            ProcessIsolatedRunSequences();

            // Сброс уровней пробельных символов
            ResetWhitespaceLevels();

            // Очистка
            AssignLevelsToCodePointsRemovedByX9();
        }


        /// <summary>Исходные типы Directionality, предоставленные вызывающей стороной.</summary>
        Slice<Directionality> _originalTypes;

        /// <summary>Типы парных скобок, предоставленные вызывающей стороной.</summary>
        Slice<PairedBracketType> _pairedBracketTypes;

        /// <summary>Значения парных скобок, предоставленные вызывающей стороной.</summary>
        Slice<int> _pairedBracketValues;

        /// <summary>Признак известного наличия скобок во входных данных.</summary>
        bool _hasBrackets;

        /// <summary>True, если известно о наличии участков вложенности во входных данных.</summary>
        bool _hasEmbeddings;

        /// <summary>True, если известно о наличии изолирующих участков во входных данных.</summary>
        bool _hasIsolates;

        /// <summary>Двунаправленное сопоставление пар начала и конца изолирующих участков.</summary>
        /// <remarks>
        /// The forward mapping maps the start index to the end index.
        /// The reverse mapping maps the end index to the start index.
        /// </remarks>
        BiDictionary<int, int> _isolatePairs = new BiDictionary<int, int>();

        /// <summary>Рабочие типы Directionality.</summary>
        Slice<Directionality> _workingTypes;

        /// <summary>Массив, лежащий в основе _workingTypes.</summary>
        Buffer<Directionality> _workingTypesBuffer = new Buffer<Directionality>();

        /// <summary>Определённые уровни.</summary>
        Slice<sbyte> _resolvedLevels;

        /// <summary>Массив, лежащий в основе _resolvedLevels.</summary>
        Buffer<sbyte> _resolvedLevelsBuffer = new Buffer<sbyte>();

        /// <summary>Определённый уровень вложенности абзаца.</summary>
        sbyte _paragraphEmbeddingLevel;

        /// <summary>Элемент стека состояния при определении явных уровней вложенности.</summary>
        struct Status
        {
            public sbyte EmbeddingLevel;
            public Directionality OverrideStatus;
            public bool IsolateStatus;
        }

        /// <summary>Стек состояния при обработке явной вложенности и изолирующих участков.</summary>
        Stack<Status> _statusStack = new Stack<Status>();

        /// <summary>Сопоставление для виртуального удаления символов по правилу X9.</summary>
        Buffer<int> _X9Map = new Buffer<int>();

        /// <summary>Повторно используемый список участков уровней.</summary>
        List<LevelRun> _levelRuns = new List<LevelRun>();

        /// <summary>Сопоставление текущей изолирующей последовательности, построенное объединением участков уровней из сопоставления X9.</summary>
        Buffer<int> _isolatedRunMapping = new Buffer<int>();

        /// <summary>Стек ожидающих начал изолирующих участков для FindIsolatePairs().</summary>
        Stack<int> _pendingIsolateOpenings = new Stack<int>();

        /// <summary>Строит список пар изолирующих границ для среза направлений по правилу BD9.</summary>
        void FindIsolatePairs()
        {
            // Избыточно?
            if (!_hasIsolates)
                return;

            // Повторно проверяем по ходу обработки и сбрасываем флаг,
            // если пар изоляторов на самом деле нет: тогда
            // можно будет пропустить некоторые последующие действия.
            _hasIsolates = false;

            // Правило BD9...
            _pendingIsolateOpenings.Clear();
            for (int i = 0; i < _originalTypes.Length; i++)
            {
                var t = _originalTypes[i];
                if (t == Directionality.LRI || t == Directionality.RLI || t == Directionality.FSI)
                {
                    _pendingIsolateOpenings.Push(i);
                    _hasIsolates = true;
                }
                else if (t == Directionality.PDI)
                {
                    if (_pendingIsolateOpenings.Count > 0)
                    {
                        _isolatePairs.Add(_pendingIsolateOpenings.Pop(), i);
                    }
                    _hasIsolates = true;
                }
            }
        }


        /// <summary>Определяет явные уровни вложенности по исходным данным, реализуя правила X1–X8.</summary>
        private void ResolveExplicitEmbeddingLevels()
        {
            // Избыточно?
            if (!_hasIsolates && !_hasEmbeddings)
                return;

            // Рабочие переменные
            _statusStack.Clear();
            int overflowIsolateCount = 0;
            int overflowEmbeddingCount = 0;
            int validIsolateCount = 0;

            // Константы
            const int maxStackDepth = 125;

            // Правило X1 — подготовка начального состояния
            _statusStack.Clear();
            _statusStack.Push(new Status()
            {
                EmbeddingLevel = _paragraphEmbeddingLevel,
                OverrideStatus = Directionality.ON,         // Нейтральный тип
                IsolateStatus = false,
            });


            // Обработка всех символов
            for (int i = 0; i < _originalTypes.Length; i++)
            {
                switch (_originalTypes[i])
                {
                    case Directionality.RLE:
                        {
                            // Правило X2
                            var newLevel = (sbyte)((_statusStack.Peek().EmbeddingLevel + 1) | 1);
                            if (newLevel <= maxStackDepth && overflowIsolateCount == 0 && overflowEmbeddingCount == 0)
                            {
                                _statusStack.Push(new Status()
                                {
                                    EmbeddingLevel = newLevel,
                                    OverrideStatus = Directionality.ON,
                                    IsolateStatus = false,
                                });

                                _resolvedLevels[i] = newLevel;
                            }
                            else
                            {
                                if (overflowIsolateCount == 0)
                                    overflowEmbeddingCount++;
                            }
                            break;
                        }

                    case Directionality.LRE:
                        {
                            // Правило X3
                            var newLevel = (sbyte)((_statusStack.Peek().EmbeddingLevel + 2) & ~1);
                            if (newLevel < maxStackDepth && overflowIsolateCount == 0 && overflowEmbeddingCount == 0)
                            {
                                _statusStack.Push(new Status()
                                {
                                    EmbeddingLevel = newLevel,
                                    OverrideStatus = Directionality.ON,
                                    IsolateStatus = false,
                                });

                                _resolvedLevels[i] = newLevel;
                            }
                            else
                            {
                                if (overflowIsolateCount == 0)
                                    overflowEmbeddingCount++;
                            }
                            break;
                        }

                    case Directionality.RLO:
                        {
                            // Правило X4
                            var newLevel = (sbyte)((_statusStack.Peek().EmbeddingLevel + 1) | 1);
                            if (newLevel <= maxStackDepth && overflowIsolateCount == 0 && overflowEmbeddingCount == 0)
                            {
                                _statusStack.Push(new Status()
                                {
                                    EmbeddingLevel = newLevel,
                                    OverrideStatus = Directionality.R,
                                    IsolateStatus = false,
                                });

                                _resolvedLevels[i] = newLevel;
                            }
                            else
                            {
                                if (overflowIsolateCount == 0)
                                    overflowEmbeddingCount++;
                            }
                            break;
                        }

                    case Directionality.LRO:
                        {
                            // Правило X5
                            var newLevel = (sbyte)((_statusStack.Peek().EmbeddingLevel + 2) & ~1);
                            if (newLevel <= maxStackDepth && overflowIsolateCount == 0 && overflowEmbeddingCount == 0)
                            {
                                _statusStack.Push(new Status()
                                {
                                    EmbeddingLevel = newLevel,
                                    OverrideStatus = Directionality.L,
                                    IsolateStatus = false,
                                });

                                _resolvedLevels[i] = newLevel;
                            }
                            else
                            {
                                if (overflowIsolateCount == 0)
                                    overflowEmbeddingCount++;
                            }
                            break;
                        }

                    case Directionality.RLI:
                    case Directionality.LRI:
                    case Directionality.FSI:
                        {
                            // Правила X5a, X5b и X5c
                            var resolvedIsolate = _originalTypes[i];

                            if (resolvedIsolate == Directionality.FSI)
                            {
                                if (!_isolatePairs.TryGetValue(i, out var endOfIsolate))
                                {
                                    endOfIsolate = _originalTypes.Length;
                                }
                                // Правило X5c
                                if (ResolveEmbeddingLevel(_originalTypes.SubSlice(i + 1, endOfIsolate - (i + 1))) == 1)
                                    resolvedIsolate = Directionality.RLI;
                                else
                                    resolvedIsolate = Directionality.LRI;
                            }

                            // Замена уровня RLI текущим уровнем вложенности
                            var tos = _statusStack.Peek();
                            _resolvedLevels[i] = tos.EmbeddingLevel;

                            // Применение переопределения
                            if (tos.OverrideStatus != Directionality.ON)
                            {
                                _workingTypes[i] = tos.OverrideStatus;
                            }

                            // Вычисление нового уровня
                            sbyte newLevel;
                            if (resolvedIsolate == Directionality.RLI)
                                newLevel = (sbyte)((tos.EmbeddingLevel + 1) | 1);
                            else
                                newLevel = (sbyte)((tos.EmbeddingLevel + 2) & ~1);

                            // Допустим?
                            if (newLevel <= maxStackDepth && overflowIsolateCount == 0 && overflowEmbeddingCount == 0)
                            {
                                validIsolateCount++;
                                _statusStack.Push(new Status()
                                {
                                    EmbeddingLevel = newLevel,
                                    OverrideStatus = Directionality.ON,
                                    IsolateStatus = true,
                                });
                            }
                            else
                            {
                                overflowIsolateCount++;
                            }
                            break;
                        }

                    case Directionality.BN:
                        {
                            // Упомянуто в правиле X6: «для всех типов, кроме ..., BN, ...»
                            // Без действия
                            break;
                        }

                    default:
                        {
                            // Правило X6
                            var tos = _statusStack.Peek();
                            _resolvedLevels[i] = tos.EmbeddingLevel;
                            if (tos.OverrideStatus != Directionality.ON)
                            {
                                _workingTypes[i] = tos.OverrideStatus;
                            }
                            break;
                        }

                    case Directionality.PDI:
                        {
                            // Правило X6a
                            if (overflowIsolateCount > 0)
                            {
                                overflowIsolateCount--;
                            }
                            else if (validIsolateCount != 0)
                            {
                                overflowEmbeddingCount = 0;
                                while (!_statusStack.Peek().IsolateStatus)
                                    _statusStack.Pop();
                                _statusStack.Pop();
                                validIsolateCount--;
                            }

                            var tos = _statusStack.Peek();
                            _resolvedLevels[i] = tos.EmbeddingLevel;
                            if (tos.OverrideStatus != Directionality.ON)
                            {
                                _workingTypes[i] = tos.OverrideStatus;
                            }
                            break;
                        }

                    case Directionality.PDF:
                        {
                            // Правило X7
                            if (overflowIsolateCount == 0)
                            {
                                if (overflowEmbeddingCount > 0)
                                {
                                    overflowEmbeddingCount--;
                                }
                                else
                                {
                                    if (!_statusStack.Peek().IsolateStatus && _statusStack.Count >= 2)
                                    {
                                        _statusStack.Pop();
                                    }
                                }
                            }
                            break;
                        }

                    case Directionality.B:
                        {
                            // Правило X8
                            _resolvedLevels[i] = _paragraphEmbeddingLevel;
                            break;
                        }


                }
            }
        }


        /// <summary>Определяет уровень вложенности абзаца, если он не задан явно. Также используется правилом X5c для изолирующих последовательностей FSI.</summary>
        /// <param name="data">The data to be evaluated</param>
        /// <returns>The resolved embedding level</returns>
        public sbyte ResolveEmbeddingLevel(Slice<Directionality> data)
        {
            // Правило P2
            for (var i = 0; i < data.Length; ++i)
            {
                switch (data[i])
                {
                    case Directionality.L:
                        // Правило P3
                        return 0;

                    case Directionality.AL:
                    case Directionality.R:
                        // Правило P3
                        return 1;

                    case Directionality.FSI:
                    case Directionality.LRI:
                    case Directionality.RLI:
                        // Пропуск пар изоляторов
                        // (Работаем со срезом, поэтому нужно скорректировать индексы,
                        //  используемые для отображения isolatePairs.)
                        if (_isolatePairs.TryGetValue(data.Start + i, out i))
                        {
                            i -= data.Start;
                        }
                        else
                        {
                            i = data.Length;
                        }
                        break;
                }
            }

            // Правило P3
            return 0;
        }

        /// <summary>Строит сопоставление исходных позиций данных без всех типов, указанных правилом X9.</summary>
        void BuildX9RemovalMap()
        {
            // Резервирование места для отображения x9
            _X9Map.Length = _originalTypes.Length;

            if (_hasEmbeddings || _hasIsolates)
            {
                // Построение отображения, удаляющего все символы x9
                var j = 0;
                for (int i = 0; i < _originalTypes.Length; i++)
                {
                    if (!IsRemovedByX9(_originalTypes[i]))
                    {
                        _X9Map[j++] = i;
                    }
                }

                // Установка итоговой длины
                _X9Map.Length = j;
            }
            else
            {
                for (int i = 0, count = _originalTypes.Length; i < count; i++)
                {
                    _X9Map[i] = i;
                }
            }

        }

        /// <summary>Находит исходный индекс символа для записи сопоставления X9.</summary>
        /// <param name="index">Index in the x9 removal map</param>
        /// <returns>Index to the original data</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int mapX9(int index)
        {
            //return index < _X9Map.Length ? _X9Map[index] : _originalTypes.Length;
            return _X9Map[index];
        }

        /// <summary>Описывает участок уровня — непрерывную последовательность одинаковых уровней.</summary>
        struct LevelRun
        {
            public LevelRun(int start, int length, int level, Directionality sos, Directionality eos)
            {
                this.start = start;
                this.length = length;
                this.level = level;
                this.sos = sos;
                this.eos = eos;
            }
            public int start;
            public int length;
            public int level;
            public Directionality sos;
            public Directionality eos;
        }

        /// <summary>Добавляет новый участок уровня.</summary>
        /// <remarks>
        /// This method resolves the sos and eos values for the run
        /// and adds the run to the list
        /// /// </remarks>
        /// <param name="start">The index of the start of the run (in x9 removed units)</param>
        /// <param name="length">The length of the run (in x9 removed units)</param>
        /// <param name="level">The level of the run</param>
        void AddLevelRun(int start, int length, int level)
        {
            // Получение исходных индексов первого и последнего символов участка
            int firstCharIndex = mapX9(start);
            int lastCharIndex = mapX9(start + length - 1);

            // Вычисление sos
            int i = firstCharIndex - 1;
            while (i >= 0 && IsRemovedByX9(_originalTypes[i]))
                i--;
            var prevLevel = i < 0 ? _paragraphEmbeddingLevel : _resolvedLevels[i];
            var sos = DirectionFromLevel(Math.Max(prevLevel, level));

            // Вычисление eos
            var lastType = _workingTypes[lastCharIndex];
            int nextLevel;
            if (lastType == Directionality.LRI || lastType == Directionality.RLI || lastType == Directionality.FSI)
            {
                nextLevel = _paragraphEmbeddingLevel;
            }
            else
            {
                i = lastCharIndex + 1;
                while (i < _originalTypes.Length && IsRemovedByX9(_originalTypes[i]))
                    i++;
                nextLevel = i >= _originalTypes.Length ? _paragraphEmbeddingLevel : _resolvedLevels[i];
            }
            var eos = DirectionFromLevel(Math.Max(nextLevel, level));

            // Добавление участка
            _levelRuns.Add(new LevelRun(start, length, level, sos, eos));
        }

        /// <summary>Находит все участки одинакового уровня, заполняя _levelRuns.</summary>
        void FindLevelRuns()
        {
            int currentLevel = -1;
            int runStart = 0;
            for (int i = 0; i < _X9Map.Length; ++i)
            {
                int level = _resolvedLevels[mapX9(i)];
                if (level != currentLevel)
                {
                    if (currentLevel != -1)
                    {
                        AddLevelRun(runStart, i - runStart, currentLevel);
                    }
                    currentLevel = level;
                    runStart = i;
                }
            }

            // Не забываем последний участок одного уровня
            if (currentLevel != -1)
            {
                AddLevelRun(runStart, _X9Map.Length - runStart, currentLevel);
            }
        }

        /// <summary>По индексу символа находит участок уровня, начинающийся с этой позиции.</summary>
        /// <param name="index">The index into the original (unmapped) data</param>
        /// <returns>The index of the run that starts at that index</returns>
        int FindRunForIndex(int index)
        {
            for (int i = 0; i < _levelRuns.Count; i++)
            {
                // Переданный индекс относится к исходным данным до фильтрации x9, но
                // диапазоны участков одного уровня — к данным после неё. Преобразуем
                // индекс перед сравнением.
                if (mapX9(_levelRuns[i].start) == index)
                    return i;
            }
            throw new InvalidOperationException("Internal error");
        }

        /// <summary>Определяет и обрабатывает все изолирующие последовательности участков.</summary>
        void ProcessIsolatedRunSequences()
        {
            // Поиск всех участков одинакового уровня
            FindLevelRuns();

            // Обрабатываем их по одному, сначала строя
            // отображение из срезов отображения x9 для каждой
            // части участка, которую нужно присоединить,
            // чтобы получить полный участок. Его отображение
            // будет помещено в _isolatedRunMapping, а затем
            // обработано методом ProcessIsolatedRunSequence().
            while (_levelRuns.Count > 0)
            {
                // Очистка отображения
                _isolatedRunMapping.Clear();

                // Объединение отображений этого участка и всех продолжающих его участков
                var runIndex = 0;
                Directionality eos = _levelRuns[0].eos;
                Directionality sos = _levelRuns[0].sos;
                int level = _levelRuns[0].level;
                while (true)
                {
                    // Получение участка
                    var r = _levelRuns[runIndex];

                    // Значение eos изолирующей последовательности равно eos
                    // последнего составляющего её участка одного уровня.
                    eos = r.eos;

                    // Удаление уже обработанного участка
                    _levelRuns.RemoveAt(runIndex);

                    // Добавление индексов отображения x9 для диапазона участка
                    // в отображение этой изолированной последовательности
                    _isolatedRunMapping.Add(_X9Map.SubSlice(r.start, r.length));

                    // Проверяем последний символ: если он изолятор с соответствующим
                    // PDI, присоединяем тот участок к текущему.
                    int lastCharacterIndex = _isolatedRunMapping[_isolatedRunMapping.Length - 1];
                    var lastType = _originalTypes[lastCharacterIndex];
                    if ((lastType == Directionality.LRI || lastType == Directionality.RLI || lastType == Directionality.FSI) &&
                            _isolatePairs.TryGetValue(lastCharacterIndex, out var nextRunIndex))
                    {
                        // Поиск индекса продолжающего участка
                        runIndex = FindRunForIndex(nextRunIndex);
                    }
                    else
                    {
                        break;
                    }
                }

                // Обработка этой изолированной последовательности
                ProcessIsolatedRunSequence(sos, eos, level);
            }
        }

        /// <summary>Уровень текущего обрабатываемого изолирующего участка.</summary>
        int _runLevel;

        /// <summary>Направление текущего обрабатываемого изолирующего участка.</summary>
        Directionality _runDirection;

        /// <summary>Длина текущего обрабатываемого изолирующего участка.</summary>
        int _runLength;

        /// <summary>Отображённый срез определённых типов текущего изолирующего участка.</summary>
        MappedSlice<Directionality> _runResolvedTypes;

        /// <summary>Отображённый срез исходных типов текущего изолирующего участка.</summary>
        MappedSlice<Directionality> _runOriginalTypes;

        /// <summary>Отображённый срез уровней текущего изолирующего участка.</summary>
        MappedSlice<sbyte> _runLevels;

        /// <summary>Отображённый срез типов парных скобок текущего изолирующего участка.</summary>
        MappedSlice<PairedBracketType> _runPairedBracketTypes;

        /// <summary>Отображённый срез значений парных скобок текущего изолирующего участка.</summary>
        MappedSlice<int> _runPairedBracketValues;

        /// <summary>Обрабатывает одну изолирующую последовательность, чьё сопоставление символов находится в _isolatedRunMapping.</summary>
        void ProcessIsolatedRunSequence(Directionality sos, Directionality eos, int runLevel)
        {
            // Создание отображений на исходные данные
            _runResolvedTypes = new MappedSlice<Directionality>(_workingTypes, _isolatedRunMapping.AsSlice());
            _runOriginalTypes = new MappedSlice<Directionality>(_originalTypes, _isolatedRunMapping.AsSlice());
            _runLevels = new MappedSlice<sbyte>(_resolvedLevels, _isolatedRunMapping.AsSlice());
            if (_hasBrackets)
            {
                _runPairedBracketTypes = new MappedSlice<PairedBracketType>(_pairedBracketTypes, _isolatedRunMapping.AsSlice());
                _runPairedBracketValues = new MappedSlice<int>(_pairedBracketValues, _isolatedRunMapping.AsSlice());
            }
            _runLevel = runLevel;
            _runDirection = DirectionFromLevel(runLevel);
            _runLength = _runResolvedTypes.Length;

            // Учёт типов символов текущего участка позволяет
            // пропустить заведомо неприменимые правила. Флаги
            // инициализируются ниже при обработке правила W1.
            bool hasEN = false;
            bool hasAL = false;
            bool hasES = false;
            bool hasCS = false;
            bool hasAN = false;
            bool hasET = false;

            // Правило W1
            // Также устанавливаем флаги hasXX
            int i;
            var prevType = sos;
            for (i = 0; i < _runLength; i++)
            {
                var t = _runResolvedTypes[i];
                switch (t)
                {
                    case Directionality.NSM:
                        _runResolvedTypes[i] = prevType;
                        break;

                    case Directionality.LRI:
                    case Directionality.RLI:
                    case Directionality.FSI:
                    case Directionality.PDI:
                        prevType = Directionality.ON;
                        break;

                    case Directionality.EN:
                        hasEN = true;
                        prevType = t;
                        break;

                    case Directionality.AL:
                        hasAL = true;
                        prevType = t;
                        break;

                    case Directionality.ES:
                        hasES = true;
                        prevType = t;
                        break;

                    case Directionality.CS:
                        hasCS = true;
                        prevType = t;
                        break;

                    case Directionality.AN:
                        hasAN = true;
                        prevType = t;
                        break;

                    case Directionality.ET:
                        hasET = true;
                        prevType = t;
                        break;

                    default:
                        prevType = t;
                        break;
                }
            }

            // Правило W2
            if (hasEN)
            {
                for (i = 0; i < _runLength; i++)
                {
                    if (_runResolvedTypes[i] == Directionality.EN)
                    {
                        for (int j = i - 1; j >= 0; j--)
                        {
                            var t = _runResolvedTypes[j];
                            if (t == Directionality.L || t == Directionality.R || t == Directionality.AL)
                            {
                                if (t == Directionality.AL)
                                {
                                    _runResolvedTypes[i] = Directionality.AN;
                                    hasAN = true;
                                }
                                break;
                            }
                        }
                    }
                }
            }

            // Правило W3
            if (hasAL)
            {
                for (i = 0; i < _runLength; i++)
                {
                    if (_runResolvedTypes[i] == Directionality.AL)
                    {
                        _runResolvedTypes[i] = Directionality.R;
                    }
                }
            }

            // Правило W4
            if ((hasES || hasCS) && (hasEN || hasAN))
            {
                for (i = 1; i < _runLength - 1; ++i)
                {
                    ref var rt = ref _runResolvedTypes[i];
                    if (rt == Directionality.ES)
                    {
                        var prevSepType = _runResolvedTypes[i - 1];
                        var succSepType = _runResolvedTypes[i + 1];

                        if (prevSepType == Directionality.EN && succSepType == Directionality.EN)
                        {
                            // ES между EN и EN
                            rt = Directionality.EN;
                        }
                    }
                    else if (rt == Directionality.CS)
                    {
                        var prevSepType = _runResolvedTypes[i - 1];
                        var succSepType = _runResolvedTypes[i + 1];

                        if ((prevSepType == Directionality.AN && succSepType == Directionality.AN) ||
                             (prevSepType == Directionality.EN && succSepType == Directionality.EN))
                        {
                            // CS между (AN и AN) или (EN и EN)
                            rt = prevSepType;
                        }
                    }
                }
            }

            // Правило W5
            if (hasET && hasEN)
            {
                for (i = 0; i < _runLength; ++i)
                {
                    if (_runResolvedTypes[i] == Directionality.ET)
                    {
                        // Поиск конца последовательности
                        int seqStart = i;
                        int seqEnd = i;
                        while (seqEnd < _runLength && _runResolvedTypes[seqEnd] == Directionality.ET)
                            seqEnd++;

                        // Перед ней или после неё находится EN?
                        if ((seqStart == 0 ? sos : _runResolvedTypes[seqStart - 1]) == Directionality.EN
                            || (seqEnd == _runLength ? eos : _runResolvedTypes[seqEnd]) == Directionality.EN)
                        {
                            // Изменение всего диапазона
                            for (int j = seqStart; i < seqEnd; ++i)
                            {
                                _runResolvedTypes[i] = Directionality.EN;
                            }
                        }

                        // Продолжение с конца последовательности
                        i = seqEnd;
                    }
                }
            }

            // Правило W6
            if (hasES || hasET || hasCS)
            {
                for (i = 0; i < _runLength; ++i)
                {
                    ref var t = ref _runResolvedTypes[i];
                    if (t == Directionality.ES || t == Directionality.ET || t == Directionality.CS)
                    {
                        t = Directionality.ON;
                    }
                }
            }

            // Правило W7.
            if (hasEN)
            {
                var prevStrongType = sos;
                for (i = 0; i < _runLength; ++i)
                {
                    ref var rt = ref _runResolvedTypes[i];
                    if (rt == Directionality.EN)
                    {
                        // Если предыдущий сильный тип был L, меняем и этот на L
                        if (prevStrongType == Directionality.L)
                        {
                            _runResolvedTypes[i] = Directionality.L;
                        }
                    }

                    // Запоминаем предыдущий сильный тип (AL уже должен быть заменён на R)
                    if (rt == Directionality.L || rt == Directionality.R)
                    {
                        prevStrongType = rt;
                    }
                }
            }

            // Правило N0 — обработка пар скобок
            if (_hasBrackets)
            {
                int count;
                var pairedBrackets = LocatePairedBrackets();
                for (i = 0, count = pairedBrackets.Count; i < count; i++)
                {
                    var pb = pairedBrackets[i];
                    var dir = InspectPairedBracket(pb);

                    // Случай «d»: внутри скобок нет сильных типов, пропускаем
                    if (dir == Directionality.ON)
                    {
                        continue;
                    }

                    // Случай «b»: найден сильный тип, совпадающий с направлением вложенности
                    if ((dir == Directionality.L || dir == Directionality.R) && dir == _runDirection)
                    {
                        SetPairedBracketDirection(pb, dir);
                        continue;
                    }

                    // Случай «c»: найден противоположный сильный тип; смотрим назад для определения контекста
                    dir = InspectBeforePairedBracket(pb, sos);
                    if (dir == _runDirection || dir == Directionality.ON)
                    {
                        dir = _runDirection;
                    }
                    SetPairedBracketDirection(pb, dir);
                }
            }


            // Правила N1 и N2 — определение нейтральных типов
            for (i = 0; i < _runLength; ++i)
            {
                var t = _runResolvedTypes[i];
                if (IsNeutralType(t))
                {
                    // Поиск конца последовательности
                    int seqStart = i;
                    int seqEnd = i;
                    while (seqEnd < _runLength && IsNeutralType(_runResolvedTypes[seqEnd]))
                        seqEnd++;

                    // Определение предшествующего типа
                    Directionality typeBefore;
                    if (seqStart == 0)
                    {
                        typeBefore = sos;
                    }
                    else
                    {
                        typeBefore = _runResolvedTypes[seqStart - 1];
                        if (typeBefore == Directionality.AN || typeBefore == Directionality.EN)
                        {
                            typeBefore = Directionality.R;
                        }
                    }

                    // Определение следующего типа
                    Directionality typeAfter;
                    if (seqEnd == _runLength)
                    {
                        typeAfter = eos;
                    }
                    else
                    {
                        typeAfter = _runResolvedTypes[seqEnd];
                        if (typeAfter == Directionality.AN || typeAfter == Directionality.EN)
                        {
                            typeAfter = Directionality.R;
                        }
                    }

                    // Определение итогового типа
                    Directionality resolvedType;
                    if (typeBefore == typeAfter)
                    {
                        // Правило N1
                        resolvedType = typeBefore;
                    }
                    else
                    {
                        // Правило N2
                        resolvedType = _runDirection;
                    }

                    // Применение изменений
                    for (int j = seqStart; j < seqEnd; j++)
                    {
                        _runResolvedTypes[j] = resolvedType;
                    }

                    // Продолжение после этого участка
                    i = seqEnd;
                }
            }

            // Правила I1 и I2 — определение неявных типов
            if ((_runLevel & 0x01) == 0)
            {
                // Правило I1 — чётный уровень
                for (i = 0; i < _runLength; i++)
                {
                    var t = _runResolvedTypes[i];
                    ref var l = ref _runLevels[i];
                    if (t == Directionality.R)
                        l++;
                    else if (t == Directionality.AN || t == Directionality.EN)
                        l += 2;
                }
            }
            else
            {
                // Правило I2 — нечётный уровень
                for (i = 0; i < _runLength; i++)
                {
                    var t = _runResolvedTypes[i];
                    ref var l = ref _runLevels[i];
                    if (t != Directionality.R)
                        l++;
                }
            }
        }

        /// <summary>Реализация IComparer для BracketPairs.</summary>
        class PairedBracketComparer : IComparer<BracketPair>
        {
            int IComparer<BracketPair>.Compare(BracketPair x, BracketPair y)
            {
                return x.OpeningIndex - y.OpeningIndex;
            }
        }

        /// <summary>Общий экземпляр средства сравнения PairedBracket.</summary>
        static PairedBracketComparer _pairedBracketComparer = new PairedBracketComparer();

        /// <summary>Максимальная глубина сопоставления парных скобок.</summary>
        const int MaxPairedBracketDepth = 63;

        /// <summary>Повторно используемый список ожидающих открывающих скобок для LocatePairedBrackets.</summary>
        List<int> _pendingOpeningBrackets = new List<int>();

        /// <summary>Определённый список парных скобок.</summary>
        List<BracketPair> _pairedBrackets = new List<BracketPair>();

        /// <summary>Находит все парные скобки текущего изолирующего участка.</summary>
        /// <returns>A sorted list of BracketPairs</returns>
        List<BracketPair> LocatePairedBrackets()
        {
            // Очистка рабочих коллекций
            _pendingOpeningBrackets.Clear();
            _pairedBrackets.Clear();

            // Частый вызов List.Sort расходует память: внутри
            // выделяется объект ArraySorted. Поскольку список редко
            // содержит много элементов (в большинстве абзацев всего несколько
            // пар скобок или ни одной), обычно используем простой линейный
            // поиск со вставкой. Если парных скобок больше `sortLimit`, прекращаем
            // линейный поиск и вставку и вызываем List.Sort в конце.
            const int sortLimit = 8;

            // Обработка всех символов участка с поиском парных скобок
            for (int ich = 0, length = _runLength; ich < length; ich++)
            {
                // Пропуск ненейтральных символов
                if (_runResolvedTypes[ich] != Directionality.ON)
                    continue;

                switch (_runPairedBracketTypes[ich])
                {
                    case PairedBracketType.o:
                        if (_pendingOpeningBrackets.Count == MaxPairedBracketDepth)
                            goto exit;

                        _pendingOpeningBrackets.Insert(0, ich);
                        break;

                    case PairedBracketType.c:
                        // Проверка наличия пары
                        for (int i = 0; i < _pendingOpeningBrackets.Count; i++)
                        {
                            if (_runPairedBracketValues[ich] == _runPairedBracketValues[_pendingOpeningBrackets[i]])
                            {
                                // Добавление этой пары скобок
                                var opener = _pendingOpeningBrackets[i];
                                if (_pairedBrackets.Count < sortLimit)
                                {
                                    int ppi = 0;
                                    while (ppi < _pairedBrackets.Count && _pairedBrackets[ppi].OpeningIndex < opener)
                                    {
                                        ppi++;
                                    }
                                    _pairedBrackets.Insert(ppi, new BracketPair(opener, ich));
                                }
                                else
                                {
                                    _pairedBrackets.Add(new BracketPair(opener, ich));
                                }

                                // Удаление элементов до найденной открывающей скобки включительно
                                _pendingOpeningBrackets.RemoveRange(0, i + 1);
                                break;
                            }
                        }
                        break;
                }
            }

        exit:
            // Требуется сортировка?
            if (_pairedBrackets.Count > sortLimit)
                _pairedBrackets.Sort(_pairedBracketComparer);

            return _pairedBrackets;
        }

        /// <summary>Проверяет пару скобок и определяет её сильное направление.</summary>
        /// <param name="pb">The paired bracket to be inpected</param>
        /// <returns>The direction of the bracket set content</returns>
        Directionality InspectPairedBracket(BracketPair pb)
        {
            var dirEmbed = DirectionFromLevel(_runLevel);
            var dirOpposite = Directionality.ON;
            for (int ich = pb.OpeningIndex + 1; ich < pb.ClosingIndex; ich++)
            {
                var dir = GetStrongTypeN0(_runResolvedTypes[ich]);
                if (dir == Directionality.ON)
                    continue;
                if (dir == dirEmbed)
                    return dir;
                dirOpposite = dir;
            }
            return dirOpposite;
        }

        /// <summary>Ищет сильный тип перед парой скобок.</summary>
        /// <param name="pb">The paired bracket set to be inspected</param>
        /// <param name="sos">The sos in case nothing found before the bracket</param>
        /// <returns>The strong direction before the brackets</returns>
        Directionality InspectBeforePairedBracket(BracketPair pb, Directionality sos)
        {
            for (int ich = pb.OpeningIndex - 1; ich >= 0; --ich)
            {
                var dir = GetStrongTypeN0(_runResolvedTypes[ich]);
                if (dir != Directionality.ON)
                    return dir;
            }
            return sos;
        }

        /// <summary>Задаёт направление пары скобок, включая направление NSM внутри скобок и после них.</summary>
        /// <param name="pb">The paired brackets</param>
        /// <param name="dir">The resolved direction for the bracket pair</param>
        void SetPairedBracketDirection(BracketPair pb, Directionality dir)
        {
            // Установка направления скобок
            _runResolvedTypes[pb.OpeningIndex] = dir;
            _runResolvedTypes[pb.ClosingIndex] = dir;

            // Установка направления NSM внутри скобок
            for (int i = pb.OpeningIndex + 1; i < pb.ClosingIndex; i++)
            {
                if (_runOriginalTypes[i] == Directionality.NSM)
                    _runOriginalTypes[i] = dir;
                else
                    break;
            }

            // Установка направления NSM после скобок
            for (int i = pb.ClosingIndex + 1; i < _runLength; i++)
            {
                if (_runOriginalTypes[i] == Directionality.NSM)
                    _runResolvedTypes[i] = dir;
                else
                    break;
            }
        }

        /// <summary>Хранит начальный и конечный индексы пары скобок.</summary>
        struct BracketPair
        {
            /// <summary>Индекс открывающей скобки.</summary>
            public int OpeningIndex;

            /// <summary>Индекс закрывающей скобки.</summary>
            public int ClosingIndex;

            /// <summary>Создаёт новую пару скобок.</summary>
            /// <param name="openingIndex">Index of the opening bracket</param>
            /// <param name="closingIndex">Index of the closing bracket</param>
            public BracketPair(int openingIndex, int closingIndex)
            {
                this.OpeningIndex = openingIndex;
                this.ClosingIndex = closingIndex;
            }
        }

        /// <summary>Сбрасывает уровни пробельных символов по правилу L1.</summary>
        void ResetWhitespaceLevels()
        {
            for (int i = 0; i < _resolvedLevels.Length; i++)
            {
                var t = _originalTypes[i];
                if (t == Directionality.B || t == Directionality.S)
                {
                    // Правило L1, пункты один и два.
                    _resolvedLevels[i] = _paragraphEmbeddingLevel;

                    // Правило L1, пункт три.
                    for (int j = i - 1; j >= 0; --j)
                    {
                        if (IsWhitespace(_originalTypes[j]))
                        { // Включая коды
                          // форматирования
                            _resolvedLevels[j] = _paragraphEmbeddingLevel;
                        }
                        else
                        {
                            break;
                        }
                    }
                }
            }

            // Правило L1, пункт четыре.
            for (int j = _resolvedLevels.Length - 1; j >= 0; j--)
            {
                if (IsWhitespace(_originalTypes[j]))
                { // Включая коды форматирования
                    _resolvedLevels[j] = _paragraphEmbeddingLevel;
                }
                else
                {
                    break;
                }
            }
        }

        /// <summary>Назначает уровни символам, которые удалило бы правило X9, сохраняя целостность участков, иначе разрываемых управляющими символами изоляции и вложенности.</summary>
        void AssignLevelsToCodePointsRemovedByX9()
        {
            // Избыточно?
            if (!_hasIsolates && !_hasEmbeddings)
                return;

            // Без действия?
            if (_workingTypes.Length == 0)
                return;

            // Исправление первого символа
            if (_resolvedLevels[0] < 0)
                _resolvedLevels[0] = _paragraphEmbeddingLevel;
            if (IsRemovedByX9(_originalTypes[0]))
                _workingTypes[0] = _originalTypes[0];

            for (int i = 1, length = _workingTypes.Length; i < length; i++)
            {
                var t = _originalTypes[i];
                if (IsRemovedByX9(t))
                {
                    _workingTypes[i] = t;
                    _resolvedLevels[i] = _resolvedLevels[i - 1];
                }
            }
        }

        /// <summary>Проверяет, представляет ли тип направления пробельный символ.</summary>
        /// <param name="biditype"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool IsWhitespace(Directionality biditype)
        {
            switch (biditype)
            {
                case Directionality.LRE:
                case Directionality.RLE:
                case Directionality.LRO:
                case Directionality.RLO:
                case Directionality.PDF:
                case Directionality.LRI:
                case Directionality.RLI:
                case Directionality.FSI:
                case Directionality.PDI:
                case Directionality.BN:
                case Directionality.WS:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Преобразует уровень в направление: нечётный — RTL, чётный — LTR.</summary>
        /// <param name="level">The level to convert</param>
        /// <returns>A directionality</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Directionality DirectionFromLevel(int level)
        {
            return ((level & 0x1) == 0) ? Directionality.L : Directionality.R;
        }

        /// <summary>Проверяет, удаляется ли направление по правилу X9.</summary>
        /// <param name="biditype">The bidi type to check</param>
        /// <returns>True if rule X9 would remove this character; otherwise false</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsRemovedByX9(Directionality biditype)
        {
            switch (biditype)
            {
                case Directionality.LRE:
                case Directionality.RLE:
                case Directionality.LRO:
                case Directionality.RLO:
                case Directionality.PDF:
                case Directionality.BN:
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>Проверяет нейтральность направления для правил N1 и N2.</summary>
        /// <param name="dir"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool IsNeutralType(Directionality dir)
        {
            switch (dir)
            {
                case Directionality.B:
                case Directionality.S:
                case Directionality.WS:
                case Directionality.ON:
                case Directionality.RLI:
                case Directionality.LRI:
                case Directionality.FSI:
                case Directionality.PDI:
                    return true;
            }

            return false;
        }

        /// <summary>Сопоставляет направление сильному типу для правила N0.</summary>
        /// <param name="dir">The direction to map</param>
        /// <returns>A strong direction - R, L or ON</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        Directionality GetStrongTypeN0(Directionality dir)
        {
            switch (dir)
            {
                case Directionality.EN:
                case Directionality.AN:
                case Directionality.AL:
                case Directionality.R:
                    return Directionality.R;
                case Directionality.L:
                    return Directionality.L;
                default:
                    return Directionality.ON;
            }
        }
    }
}
