# Coastal Horde Survival — мод для The Long Dark

Оборона Прибрежного шоссе: зажгите сигнальные костры, отбейте волны зверей и ледяных мертвецов, переживите финал под северным сиянием и дойдите до гаража «Куонсет».

*A wave-survival mod for The Long Dark: light the signal bonfires on Coastal Highway, hold off wildlife and frozen undead, survive the three-stage aurora finale. In-game text is Russian only.*

## Что внутри
- 6, 8 или 12 костров: на лёгкой, обычной и тяжёлой сложности. Костёр разгорается 45 секунд, и всё это время его надо защищать.
- Своё событие или задание у каждого костра: пурга, стая волков, туман с лосем, мёртвые лесорубы, логово, два огня подряд.
- Волки, медведи, лоси, пумы, ледяные мертвецы и вендиго в оленьем черепе.
- Возврат к огню: пока горит хотя бы один костёр, смерть возвращает к нему. Обычно костёр после этого гаснет.
- Финал в три этапа и погоня на пути к гаражу.
- Тайники и сбросы с оружием, карта, 14 достижений, сохранение забега.

## Установка
Проверено на The Long Dark 2.61 и MelonLoader 0.7.2.

### Автоматически
1. [Скачайте HordeInstaller.zip](https://github.com/POWERonPC/CoastalHordeSurvival/releases/latest/download/HordeInstaller.zip) и распакуйте в любую папку, кроме папки игры.
2. Закройте игру, запустите «Установить Орду.bat» и нажмите «Установить «Орду»».

Установщик копирует сохранения в «Документы», скачивает MelonLoader 0.7.2 и мод с GitHub и сверяет контрольные суммы. Уже установленный MelonLoader и другие моды не трогает. Код открыт: [installer/HordeInstaller.ps1](installer/HordeInstaller.ps1). Нужны Windows и [.NET 6.0 Runtime x64](https://dotnet.microsoft.com/download/dotnet/6.0).

### Вручную
1. Сделайте копию своих сохранений.
2. Установите [MelonLoader](https://github.com/LavaGang/MelonLoader) 0.7.2 и один раз запустите игру.
3. [Скачайте CoastalHordeSurvival.dll](https://github.com/POWERonPC/CoastalHordeSurvival/releases/latest/download/CoastalHordeSurvival.dll) и положите в папку `Mods` игры.
4. Загрузите выживание на Прибрежном шоссе. Лучше завести для этого отдельную игру.

Чтобы убрать мод, удалите этот файл из `Mods`.

## Клавиши
| Клавиша | Действие |
| --- | --- |
| F1 | карта, второе нажатие — достижения |
| Ctrl+F1 | сложность |
| Shift+F1 | короткий забег на 6 костров |
| F4 | скрыть или показать панель |
| Ctrl+F4 | яркость ночи |
| F5 | пауза и продолжение |
| Alt+F5 | начать забег заново |
| Ctrl+F5 | сброс с припасами |
| F10 | следующая волна сразу |
| Alt+F10 | волна мертвецов |

## Сборка
Нужен .NET SDK 6 и игра с установленным MelonLoader, который создаёт библиотеки в `MelonLoader/Il2CppAssemblies`.

```
cd src
dotnet build -c Release -p:TldDir="C:\путь\к\TheLongDark"
```

## О проекте
Неофициальный мод. The Long Dark принадлежит Hinterland Studio; файлов игры в репозитории нет, подложка карты нарисована по рельефу игры. Код — под лицензией MIT.

Канал: [POWERonPC](https://www.youtube.com/@POWERonPC)

## Версия 1.15.0
Новое: своё событие или задание у каждого костра и погоня на пути к гаражу. Обе части новые, поэтому возможны ошибки: пишите о них в [Issues](https://github.com/POWERonPC/CoastalHordeSurvival/issues).
