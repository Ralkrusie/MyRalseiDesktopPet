"""Development only: arrange CLI --original exports; never alter source pixels."""
from pathlib import Path
import argparse
import hashlib
import json
import shutil
import subprocess
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
CLI = Path(r'D:\Tools\UTdrSpriteLibrary\UTdrSpriteLibrary-0.3.0\backend\utdr.exe')
PACKAGE = '048b59e1c83c00c9dfc3e0711e310d44f84e9ac4df0dcc115fbd7bec4c801c0b'
SPRITES = {
    'spr_plat_ralsei_falling': 'f6647e6697997e11c7fcb8aeb56e3f4b8212cf957c9339f6843974088188da21',
    'spr_plat_ralsei_splat': '2ab73ca3c7c6a4a6a57ab221238d7bc055fac24eca95dd3a81e65ec67b4affe9',
    'spr_plat_ralsei_hanging_head': '1bea97108cabd46cb5b7248ab7d5ea3a871f3d8d5365c8a92e527e5c72582517',
    'spr_plat_ralsei_hanging_torso': 'f50401efb5fa684398532a740603547f991949320eaa1e3c6f765099a51dd6c5',
    'spr_plat_ralsei_hanging_back': 'fdda07ae0bf543eadadc6c08bec5b1270e9bf162dcd50c8ddd8390efa237ed2d',
    'spr_plat_ralsei_hanging_back_loop': '8fba5dfc7c565911364f87d288a02b8c4c9812d37716b77de53b402f072e1067',
    'spr_ralsei_decorate_tree': '4eb8b7a016cb9e6f496d28d1809806acecf4988d6291e9db8e42c347bcd713cd',
    'spr_tea_party_cup': 'efd0db3b5d4a36cd2212faafd74962d66e1c7bd204a59965d8225f89c21fac23',
    'spr_tea_party_pot': 'a6665d6fb446becab413748ac78de45369781c5e407b8260f9f56a8873f36687',
    'spr_tea_party_ralsei_pour': '9218e1ee479cbc6aa9ad71a95efb0a9f14c70058fa76d45821bd6f9f660de47d',
    'spr_tea_party_ralsei_put_down': 'dbf6c08af4d76baf8a1784a104a717d92bf7d82a317616ca1437fcb83ac1e131',
    'spr_ralsei_eat_cheese': '14c8d1a08174b0936e1701d92bd039555eb694fa6916272457dc5347cc44cd10',
    'spr_green_plate': '8c17927e9eac1a8c30799354eb275b31d3e9a6704a21f7f1362c09c6e7fecc98',
    'spr_cheese_smallening': '63ded1e80cba6d3653c50c85e63b2875f74a499943e5b384eb9ed8d374b41fbb',
    'spr_ralseib_sing': 'b3b15ee2806e7315578d1cb40d1b206eb3e14231a639b6a3bc369c5c2b77d375',
    'spr_ralsei_pirouette_hat': '418f7232130720213d0738297d164c19c6dc5d3696461a66c983eaf9bb6462b4',
    'spr_ralseib_bow': 'a83ac6d2c303153f56f0fd085ef07761c6d9e2baf949546bef8202a6f4b34e3c',
    'spr_ralsei_climbl_windl': '2188a57de85f56f6a97f71568184bd9b4e38d40d308cd7755bc51f5a3125963e',
    'spr_ralsei_climbl_windr': '32aa3049b19f243023958e0686e449aeec859a95c5a1d264da0fddf7df76f9b6',
    'spr_ralsei_climbr_windl': '9cb52f36a1fe16b819f7161d68468353bb531e8aef87b34440bd9854d6c0c4c0',
    'spr_ralsei_climbr_windr': '41aa62fd37ab44b0889bde49b1910a3e77768079dc243e28c5290210b6b13d91',
    'spr_ralsei_idleu_windl': '3258f6468b7cfdb262296a02b56dbc9b11ea12f2b8422235a4387ee4956622fb',
    'spr_ralsei_idleu_windr': '9a165ee2f1f22d946b18b99e7bbd70691ea62c6a60db9673302cfd91d21a0efc',
    'spr_ralsei_walkd_windl': '1fe2322b720862b16bb38fe6aa34b72227eec9f0726d5be794920f7e4d12347e',
    'spr_ralsei_walkd_windr': '9d9b9fb7bd98b42202061fc2195ff1a458b7e0c3f71a5c12f7d6fe3a08d56d76',
    'spr_ralsei_walkl_windl': 'f324177bd3f003fa5473ef30d45b3438939e9f9b80751f21a7e3467749f26442',
    'spr_ralsei_walkl_windr': '6f3bfc6cd066e40835b13fe424b5d0b9b24eafd0b70711ed73bbbc4858c46aa3',
    'spr_ralsei_walkr_windl': 'dad2471933ff0ad5aeba1b0384265a28ccfd9c12058e8281ab22dc1e3091f8e9',
    'spr_ralsei_walkr_windr': 'c305fe794959adff2e1b964364da1794c12912e341090f1fd9b7f8e2a649a5b7',
    'spr_ralsei_walku_windl': '133f9daca930305dca5a0b1d5a664f67868f90ceca10a716f44afc57442c96d0',
    'spr_ralsei_walku_windr': '169009c86690a5b6731ce0ba00717fb68fcec495a3c5503cd34269c144e0c5ea',
    'spr_plat_ralsei_idle_windl': 'ab6f2b4c25a50364c0b1c189ba8c9458e17e60f638f878a105c7cbf0c7d4648c',
    'spr_plat_ralsei_idle_windl_strong': 'aa697798c315b8b9d2a86871c2ba0de838a8c7ce9e7d3f17abbef8acfb6ef6d3',
    'spr_plat_ralsei_idle_windr': '4cef1fe25cfe37d666683d31a8bda8dd4744a97674e1380c5b10fe80073042b1',
    'spr_plat_ralsei_idle_windr_strong': 'ba4051ef34c68528916414d50f450f38bb4bd6585286d94bde6348befb0a0673',
    'spr_ralsei_idled_windr': '8bc16b3b487f2c21ec2b865c311416fbe32d854cf1fea7c24ee164d51f8693c4',
    'spr_ralsei_idlel_windl': 'ddfbd8e4ee6327823425951ad5041d81fe67e805e6d388677a45f948732b22b3',
    'spr_ralsei_idlel_windr': 'a84dc09d32b90ab5d5328076a6ebd5b29707fb0465b76a22d4e982c71724fb4a',
    'spr_ralsei_idler_windl': 'da2b716454741ca330d5b19e635787d44975e818e52dae53690593a36179930b',
    'spr_ralsei_idler_windr': 'fdc2a5c4be15a18fb2811d1df32818a34de93784944e2f23b565744f896be2bc',
    'spr_ralseid_blush': 'aa1f93f98c452f8eef725ac17097a3fea7da12ed9fc62933509ccf79ba2b2a7d',
    'spr_ralsei_pullhat': 'cfcd81690500d539624db6dc946287b082770aaaa97fff6163cb5b24ff6d0066',
    'spr_ralsei_reveal': 'e49e45e4aa4aea747b85ed8793a26af454f831eb7a06d1c108f7df5eb34f9eb3',
    'spr_ralsei_hat': 'b5922a6448fef684b59df0a66604444d77864b30483c16a735358739ef5112d9',
    'spr_ralsei_hatdrop': 'ee1453cdd2475a08aa9d3d1d3c9a01aed17630ca7b63e80185c3e7d0d0e60477',
    'spr_plat_ralsei_idle': '726044994148f8a99877734bcf0e2c5b842c359a03c223d8446a31504164fa4c',
    'spr_ralseib_idle': '27ebca6784dc9912f33cd67bfba79289c5f6b18e4f8098f0d5676a8b70d06d82',
    'spr_plat_ralsei_run_hat': '036f79efe6de56ec0d3ea670ac92a44f28c6812d382b113367b7128fd3187325',
    'spr_plat_ralsei_halt_hat': '8c074c71485aabc3f2491ea54b87a0d03d24c8d5e08744cd218d139cc7efe529',
    'spr_plat_ralsei_halt': 'a9f11c95465307b008a91c9c35e79afbd664c914e76572fb70b07f0de43b5a97',
    'spr_ralsei_climb_90_degrees': '34ff6c2e9f175f2ee005274b125685d183c54d2f6113ad0c1d82cc2f1a2b2e77',
    'spr_ralsei_shocked_left_landed': '145b4313c339ac39993e96c2f15f882d0dcf622db63a6c9ce8f9cdc0b0e3ec21',
    'spr_ralsei_shocked_left': '5c8a3ab878e869d8d834c9468abd8f556b3fff66afb8af0db79c6b6bc48910cc',
    'spr_ralsei_dark_pose': '77e1685a5bed94c16d2ab2f4ab3bd2c20a6899a0fd75dfeef0c9b59803850a96',
    'spr_plat_ralsei_run': '4e9fa81c4423bd770be6afb034280a8b0e3b9224044d344bd34f8fc350f0036b',
    'spr_ralsei_walk_up': '48b65222c9883f7c391939e134de0145884f24e91fd0f26b29dc42cf33fc86a0',
    'spr_ralsei_slide': '663b2646928494cce16aa8a957b986daa73e6747a04857760c781d149d9f1259',
    'spr_ralsei_climb': '8ab9e4609c13bfbf07fea7e245b4e34a10dc1ce49dff52bc5daf07eda60d2b01',
    'spr_ralsei_look_up': '310ac5d2ffeb3c9ef62632ee69bb1b2893aadf663c2ce1499e69cb865edb8f92',
    'spr_ralseiu': '583e63dcee92e0651b1e0a12324da78c68366c7812bc6dabfbbdec8e09c5931a',
    'spr_ralsei_shocked_right': '32366d05b30593ca0333a342ed459095780d1d3a9fc33b3551bb147770a88187',
    'spr_ralsei_shocked_right_landed': '1843b6a7c5dfd51bef13920a32d8d219ae0108148caba7e72f99522b80446792',
    'spr_ralsei_hat_surprised_downright': 'aea755af9621ec27d3e5511013bd329ae7e726d76ab47e0889bb0ffac4069d0e',
    'spr_ralseil_blush': '8dcc067ea96f6886b704eece1c709b7f999d552a9748e62503e0de90f959818b',
    'spr_ralsei_walk_left': 'f32bc32fc1aa445b5290685290394fe696a3ee28efa19f9c008ce2a894f87f4d',
    'spr_ralsei_walk_right': 'b4c963c41caa2e6cbc26a3cc02c4ba1940c2fa7c38123409b439e3030afc44dc',
    'spr_ralseil': '4fe7814100fa7f959adcdb5467303c6f37acec103cdc3dc9d361fb48738946a9',
    'spr_ralseir': '543ca4e989deff4e788a6c0dcb5e47d561ea61a532cf974965f9fe90205740af',
    'spr_ralsei_walk_down': 'e464d875c750d06af7cb933cbb50cb0d03f6d3925d93242df56ce7cfbf639e88',
    'spr_ralseid': '37ccf54e02160a09cfbc3ba79ffb56e05ad23240d264e215f7b50c3e80a6d553',
    'spr_ralsei_idled_windl': '5d8ecca556f9e83c521047b44a634b16b1eee366ee9f7fd4c16028e573da3d3b',
    'spr_ralsei_glasses_adjust': '406553976869fb4b10e27f11e9b6eeabf007f5e0f5d3141a522171c12de03945',
    'spr_ralsei_down_playwithears': 'e1feb4b092044c4b59c8939ac722e8d94c033f659bf2ca6e06cf3aa1efbdf8cb',
    'spr_ralsei_book_look': '1c516b36f764eecc377f3f3d556b782354241496aa7938ed0c3bdf494e239119',
    'spr_ralsei_wave_start': 'd06acc171a1fb1e68358106201fb6e6f2480d15b3150c3fb8e2dd15755278f85',
    'spr_ralsei_wave_down': '06f95469c23e1eab80e82f76eaab2c93e889694a59eaf4edf9163ce0283ecb79',
    'spr_dw_castle_ralsei_books': '287815c16aa339ac8fb69d88ad7368a8c74cf4f4f558412a6e1ff49f81362d0f',
}

def cli(*args):
    result = subprocess.run([str(CLI), *args, '--json'], capture_output=True, check=True)
    data = json.loads(result.stdout.decode('utf-8'))
    assert data['ok'], data
    return data['data']

def prepare_icon():
    sprite = Image.open(ROOT/'assets'/'spr_headralsei_00.png').convert('RGBA')
    sprite = sprite.crop(sprite.getbbox())
    layers = []
    for size in (16, 20, 24, 32, 40, 48, 64, 128, 256):
        height = round(sprite.height * size / sprite.width)
        layer = Image.new('RGBA', (size, size))
        layer.paste(sprite.resize((size, height), Image.Resampling.NEAREST), (0, (size - height) // 2))
        layers.append(layer)
    layers[-1].save(ROOT/'assets'/'ralsei.ico', sizes=[im.size for im in layers], append_images=layers[:-1])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--incremental', action='store_true', help='Reuse recorded metadata for immutable variants already on disk.')
    incremental = parser.parse_args().incremental
    provenance = ROOT/'assets'/'provenance.json'
    prior_origins = {}
    if incremental and provenance.is_file():
        for frame in json.loads(provenance.read_text(encoding='utf-8'))['frames']:
            prior_origins[frame['variant']] = frame['origin']
    for chapter in sorted((ROOT/'assets'/'scenes').glob('chapter*.json')):
        for name, variant in json.loads(chapter.read_text(encoding='utf-8'))['sprites'].items():
            if SPRITES.setdefault(name, variant) != variant:
                raise ValueError(f'{name} requires a distinct alias for its {chapter.stem} variant')
    args = ['export', '--package', PACKAGE, '--original', '--output', str(ROOT/'assets'/'exported')]
    # Match immutable variant IDs; different chapters may share a sprite name.
    exports = {}
    for manifest in (ROOT/'assets'/'exported').rglob('manifest.json'):
        for record in json.loads(manifest.read_text(encoding='utf-8'))['records']:
            exports[record['variant']] = (manifest.parent, record)
    missing = [v for v in SPRITES.values() if v not in exports]
    for variant in missing:
        args.extend(['--id', variant])
    if missing:
        exported = cli(*args)
        manifest = Path(exported['folder'])/'manifest.json'
        for record in json.loads(manifest.read_text(encoding='utf-8'))['records']:
            exports[record['variant']] = (manifest.parent, record)
    records = []
    for name, variant in SPRITES.items():
        folder = ROOT/'assets'/'sprites'/name
        folder.mkdir(parents=True, exist_ok=True)
        metadata = folder/'metadata.json'
        meta = json.loads(metadata.read_text(encoding='utf-8')) if incremental and metadata.is_file() else {}
        if meta.get('id') != PACKAGE + ':' + variant or meta.get('origin') != prior_origins.get(variant):
            meta = cli('sprites', 'info', '--package', PACKAGE, '--id', variant)
            metadata.write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding='utf-8')
        exported_dir, record = exports[variant]
        files = [exported_dir/f['file'] for f in sorted(record['files'], key=lambda f:f['frame'])]
        assert len(files) == len(meta['frames'])
        for i, source in enumerate(files):
            target = folder/f'{i:02}.png'
            if not incremental or not target.is_file() or target.read_bytes() != source.read_bytes():
                shutil.copyfile(source, target)
            im = Image.open(target).convert('RGBA')
            assert im.size == (meta['width'], meta['height'])
            records.append({'sprite': name, 'variant': variant, 'frame': i, 'path': str(target.relative_to(ROOT)).replace('\\', '/'),
                            'sha256': hashlib.sha256(target.read_bytes()).hexdigest(),
                            'origin': meta['origin'], 'alpha_bounds': im.getbbox(), 'crop': None,
                            'original_bytes_preserved': source.read_bytes() == target.read_bytes()})
    (ROOT/'assets'/'provenance.json').write_text(json.dumps({'package': PACKAGE, 'tool': 'UTdrSpriteLibrary 0.3.0 --original',
        'frames': records}, ensure_ascii=False, indent=2), encoding='utf-8')
    prepare_icon()
    print(f'Prepared {len(records)} byte-identical original frames.')
