// Выбор файла чека на устройстве.
import 'dart:convert';

import 'package:file_selector/file_selector.dart';
import 'package:flutter/foundation.dart';

import 'receipt.dart';

/// Возвращает содержимое выбранного файла или null, если выбор отменён.
/// Переменная, чтобы тесты могли подставить свой файл.
Future<String?> Function() pickReceiptFile = _pick;

Future<String?> _pick() async {
  // На Android фильтр по расширению скрывает часть файлов из мессенджеров,
  // поэтому он только для Windows; содержимое всё равно проверяется.
  final file = await openFile(acceptedTypeGroups: [
    if (defaultTargetPlatform == TargetPlatform.windows)
      const XTypeGroup(label: 'Чек', extensions: ['json', 'html', 'htm']),
  ]);
  if (file == null) return null;
  if (await file.length() > 5 * 1000 * 1000) {
    throw ReceiptError('Файл слишком большой для чека');
  }
  return utf8.decode(await file.readAsBytes(), allowMalformed: true);
}
