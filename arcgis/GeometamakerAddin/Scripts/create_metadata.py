"""Create geometamaker YAML metadata for a completed ArcGIS geoprocessing run.

Invoked by GeometamakerAddin's PythonMetadataRunner via ArcGIS Pro's bundled
Python (arcgispro-py3). Not meant to be run standalone, though it can be for
manual testing:

    python create_metadata.py payload.json

``payload.json`` has the shape::

    {
      "tool_path": "analysis.Buffer",
      "user": "jdouglass",
      "timestamp": "2026-07-15T14:32:00",
      "outputs": [{"path": "C:\\data\\out.shp", "lineage": "Created by ..."}]
    }

Requires the ``geometamaker`` package (this repo) to be installed into
arcgispro-py3 (or a clone of it) - see ../../README.md.
"""
import os
import json
import sys

try:
    import arcpy
except ImportError:
    arcpy = None


def _is_file_backed_dataset(path):
    """Return True if `path` is a standalone file geometamaker can describe.

    geometamaker.describe() (see ../../src/geometamaker/geometamaker.py)
    requires the path to be a literal file on disk - it checks existence via
    fsspec/os.path before ever touching GDAL. A dataset stored inside a File
    Geodatabase, Personal Geodatabase, or enterprise database (e.g.
    ``C:\\proj.gdb\\output_fc``) is not a real file - the ``.gdb`` is a
    directory, and the dataset itself is a table inside its internal binary
    format - so `os.path.isfile` reliably distinguishes the two cases without
    depending on arcpy Describe internals.
    """
    return os.path.isfile(path)


def _describe_skip_reason(path):
    """Best-effort, human-readable reason a path was skipped, for logging."""
    if arcpy is not None:
        try:
            if arcpy.Exists(path):
                data_type = arcpy.Describe(path).dataType
                return f"stored as a '{data_type}' inside a database/workspace, not a standalone file"
        except Exception:
            pass
    return 'not a standalone file on disk'


def create_metadata_for_run(payload):
    """Create/update a geometamaker YAML for each describable output.

    Args:
        payload (dict): see module docstring for shape.

    Returns:
        list of dict: one entry per output, e.g.
            {"path": ..., "status": "ok"|"skipped"|"error", "message": ...}
    """
    import geometamaker

    results = []
    for output in payload.get('outputs', []):
        path = output.get('path')
        lineage = output.get('lineage', '')
        if not path:
            continue

        if not _is_file_backed_dataset(path):
            results.append({
                'path': path,
                'status': 'skipped',
                'message': (
                    f'Skipped: {_describe_skip_reason(path)}; '
                    'geometamaker cannot describe it yet.'),
            })
            continue

        try:
            resource = geometamaker.describe(path)
            resource.set_lineage(lineage)
            resource.write()
            results.append({'path': path, 'status': 'ok'})
        except Exception as exc:
            results.append({'path': path, 'status': 'error', 'message': str(exc)})

    return results


def main(payload_path):
    with open(payload_path, encoding='utf-8') as f:
        payload = json.load(f)

    try:
        results = create_metadata_for_run(payload)
    except ImportError as exc:
        print(json.dumps([{
            'status': 'error',
            'message': (
                f'geometamaker is not importable in this Python environment: {exc}. '
                'Install it into arcgispro-py3 (or a clone of it) - see '
                'arcgis/README.md.'),
        }]))
        sys.exit(1)

    print(json.dumps(results))
    if any(r['status'] == 'error' for r in results):
        sys.exit(1)


if __name__ == '__main__':
    main(sys.argv[1])
