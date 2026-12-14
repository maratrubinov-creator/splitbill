import 'dart:convert';
import 'dart:io';

import 'package:url_launcher/url_launcher.dart';

/// Номер сборки подставляется при сборке на GitHub.
const currentBuild = int.fromEnvironment('BUILD');

const _latest =
    'https://api.github.com/repos/maratrubinov-creator/splitbill-releases/releases/latest';

class Update {
  Update(this.build, this.url);

  final int build;
  final Uri url;
}

/// null, если установлена последняя версия.
Future<Update?> checkUpdate() async {
  final client = HttpClient()..connectionTimeout = const Duration(seconds: 10);
  try {
    final request = await client.getUrl(Uri.parse(_latest));
    request.headers.set(HttpHeaders.userAgentHeader, 'splitbill');
    request.headers.set(HttpHeaders.acceptHeader, 'application/vnd.github+json');
    final response =
        await request.close().timeout(const Duration(seconds: 15));
    if (response.statusCode != 200) {
      throw Exception('Сервер ответил ${response.statusCode}');
    }
    final body = await response
        .transform(utf8.decoder)
        .join()
        .timeout(const Duration(seconds: 15));
    final json = jsonDecode(body) as Map<String, dynamic>;
    final build =
        int.parse((json['tag_name'] as String).replaceFirst('build-', ''));
    if (build <= currentBuild) return null;
    final file =
        Platform.isAndroid ? 'splitbill.apk' : 'splitbill-windows.zip';
    final asset =
        (json['assets'] as List).firstWhere((a) => a['name'] == file);
    return Update(build, Uri.parse(asset['browser_download_url'] as String));
  } finally {
    client.close();
  }
}

Future<bool> download(Update update) =>
    launchUrl(update.url, mode: LaunchMode.externalApplication);
